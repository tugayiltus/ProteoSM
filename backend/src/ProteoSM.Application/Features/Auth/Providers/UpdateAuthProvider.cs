using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

public sealed record UpdateAuthProviderCommand<TInput>(Guid Id, uint Version, TInput? Settings)
    where TInput : class;

/// <summary>
/// Changes the settings of a login provider. An enabled provider uses them at once, so they are tested first; a failed
/// test stores nothing but its audit row (ADR-0063). Audit names the changed fields, never their values.
/// </summary>
public sealed class UpdateAuthProviderHandler(
    IAppDbContext db,
    AuthProviderStore store,
    AuthProviderTester tester,
    IAuthSecretProtector secrets,
    IAuditLog audit,
    IValidator<LdapProviderInput> ldapValidator,
    IValidator<EntraProviderInput> entraValidator,
    IValidator<OidcProviderInput> oidcValidator,
    TimeProvider clock)
{
    public async Task<AuthProviderDto> HandleAsync(UpdateAuthProviderCommand<LdapProviderInput> command, CancellationToken cancellationToken)
    {
        var input = command.Settings ?? throw AuthProviderRules.Invalid(nameof(command.Settings), ErrorCodes.Required);
        await ldapValidator.ValidateAndThrowAsync(input, cancellationToken);
        var provider = await LoadAsync(command.Id, command.Version, AuthProviderType.Ldap, cancellationToken);
        var stored = provider.Ldap!;
        if (string.IsNullOrEmpty(input.BindPassword) && input.Servers.Any(s => !stored.Servers.Any(known => IsSameServer(known, s))))
        {
            throw AuthProviderRules.SecretRequired(nameof(input.BindPassword));
        }

        if (!string.Equals(stored.UniqueIdAttribute, input.UniqueIdAttribute.Trim(), StringComparison.OrdinalIgnoreCase)
            && await db.ExternalIdentities.AnyAsync(i => i.ProviderId == provider.Id, cancellationToken))
        {
            throw new DomainException(ErrorCodes.AuthProviderUniqueIdInUse, "Linked users are known by the present unique id attribute.");
        }

        return await SaveAsync(provider, input.DisplayName, now => provider.UpdateLdap(input.ToValues(Protect(input.BindPassword)), now), cancellationToken);
    }

    public async Task<AuthProviderDto> HandleAsync(UpdateAuthProviderCommand<EntraProviderInput> command, CancellationToken cancellationToken)
    {
        var input = command.Settings ?? throw AuthProviderRules.Invalid(nameof(command.Settings), ErrorCodes.Required);
        await entraValidator.ValidateAndThrowAsync(input, cancellationToken);
        // The secret always goes to Microsoft, whatever the tenant, so it needs no second entry.
        var provider = await LoadAsync(command.Id, command.Version, AuthProviderType.Entra, cancellationToken);
        return await SaveAsync(provider, input.DisplayName, now => provider.UpdateEntra(input.ToValues(Protect(input.ClientSecret)), now), cancellationToken);
    }

    public async Task<AuthProviderDto> HandleAsync(UpdateAuthProviderCommand<OidcProviderInput> command, CancellationToken cancellationToken)
    {
        var input = command.Settings ?? throw AuthProviderRules.Invalid(nameof(command.Settings), ErrorCodes.Required);
        await oidcValidator.ValidateAndThrowAsync(input, cancellationToken);
        var provider = await LoadAsync(command.Id, command.Version, AuthProviderType.Oidc, cancellationToken);
        var stored = provider.Oidc!;
        if (string.IsNullOrEmpty(input.ClientSecret) && !(IsSameAddress(stored.Authority, input.Authority) && IsSameAddress(stored.DiscoveryUrl, input.DiscoveryUrl)))
        {
            throw AuthProviderRules.SecretRequired(nameof(input.ClientSecret));
        }

        return await SaveAsync(provider, input.DisplayName, now => provider.UpdateOidc(input.ToValues(Protect(input.ClientSecret)), now), cancellationToken);
    }

    // A stored secret is never sent to an address it was not entered for: that would hand it to whoever runs that address.
    private static bool IsSameServer(LdapProviderServer known, LdapServerAddress wanted) =>
        known.Port == wanted.Port && string.Equals(known.Host, wanted.Host.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameAddress(string? known, string? wanted) => string.Equals(known ?? string.Empty, wanted?.Trim() ?? string.Empty, StringComparison.Ordinal);

    private string? Protect(string? secret) => string.IsNullOrEmpty(secret) ? null : secrets.Protect(secret);

    private async Task<AuthProvider> LoadAsync(Guid id, uint version, AuthProviderType type, CancellationToken cancellationToken)
    {
        var provider = await store.LoadAsync(id, version, cancellationToken);
        return provider.Type == type ? provider : throw new NotFoundException(AuditEntityTypes.AuthProvider);
    }

    /// <summary>The test talks to another server, so it runs before the lock; the row version refuses a change made meanwhile.</summary>
    private async Task<AuthProviderDto> SaveAsync(AuthProvider provider, string displayName, Action<DateTimeOffset> apply, CancellationToken cancellationToken)
    {
        await store.EnsureNameFreeAsync(displayName, provider.Id, cancellationToken);
        var before = FieldsOf(provider);
        var now = clock.GetUtcNow();
        provider.Rename(displayName, now);
        apply(now);
        var after = FieldsOf(provider);
        if (provider.IsEnabled)
        {
            await EnsureTestPassesAsync(provider, cancellationToken);
        }

        await db.RunSerializedAsync(SerializationLocks.AuthProviders, async ct =>
        {
            audit.Record(AuditActions.AuthProviderUpdated, AuditEntityTypes.AuthProvider, provider.Id,
                newValues: new { ChangedFields = after.Keys.Where(field => after[field] != before[field]).ToList() });
            await db.SaveTranslatingDuplicateAsync(ErrorCodes.AuthProviderNameTaken, AuthProviderStore.NameTakenMessage, ct);
        }, cancellationToken);
        return store.ToDto(provider);
    }

    private async Task EnsureTestPassesAsync(AuthProvider provider, CancellationToken cancellationToken)
    {
        var test = await tester.TestAsync(provider, cancellationToken);
        if (test.Ok)
        {
            provider.RecordTest(ok: true, errorCode: null, clock.GetUtcNow());
            return;
        }

        db.ClearTracked();
        audit.Record(AuditActions.AuthProviderTested, AuditEntityTypes.AuthProvider, provider.Id, newValues: new { test.Ok, test.ErrorCode, ChangeRefused = true });
        await db.SaveChangesAsync(cancellationToken);
        throw new DomainException(test.ErrorCode ?? ErrorCodes.AuthDirectoryUnavailable, "The new settings of an enabled provider failed the connection test.");
    }

    private static Dictionary<string, string?> FieldsOf(AuthProvider provider)
    {
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal) { ["displayName"] = provider.DisplayName };
        if (provider.Ldap is { } ldap)
        {
            fields["servers"] = string.Join(' ', AuthProviderMapping.ServersOf(ldap));
            fields["security"] = ldap.Security.ToString();
            fields["baseDn"] = ldap.BaseDn;
            fields["bindDn"] = ldap.BindDn;
            fields["bindPassword"] = ldap.BindPasswordProtected;
            fields["userFilter"] = ldap.UserFilter;
            fields["usernameAttribute"] = ldap.UsernameAttribute;
            fields["emailAttribute"] = ldap.EmailAttribute;
            fields["firstNameAttribute"] = ldap.FirstNameAttribute;
            fields["lastNameAttribute"] = ldap.LastNameAttribute;
            fields["uniqueIdAttribute"] = ldap.UniqueIdAttribute;
            fields["timeoutSeconds"] = $"{ldap.TimeoutSeconds}";
        }

        if (provider.Oidc is { } oidc)
        {
            fields["tenantId"] = oidc.TenantId;
            fields["authority"] = oidc.Authority;
            fields["discoveryUrl"] = oidc.DiscoveryUrl;
            fields["clientId"] = oidc.ClientId;
            fields["clientSecret"] = oidc.ClientSecretProtected;
            fields["scopes"] = string.Join(' ', oidc.Scopes);
            fields["usernameClaim"] = oidc.UsernameClaim;
            fields["emailClaim"] = oidc.EmailClaim;
            fields["firstNameClaim"] = oidc.FirstNameClaim;
            fields["lastNameClaim"] = oidc.LastNameClaim;
            fields["requireVerifiedEmail"] = oidc.RequireVerifiedEmail.ToString();
        }

        return fields;
    }
}
