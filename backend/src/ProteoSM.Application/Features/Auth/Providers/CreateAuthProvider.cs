using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary>Adds a login provider, disabled and untested, at the end of the list (ADR-0063).</summary>
public sealed class CreateAuthProviderHandler(
    IAppDbContext db,
    AuthProviderStore store,
    IAuthSecretProtector secrets,
    IAuditLog audit,
    IValidator<LdapProviderInput> ldapValidator,
    IValidator<EntraProviderInput> entraValidator,
    IValidator<OidcProviderInput> oidcValidator,
    TimeProvider clock)
{
    public async Task<AuthProviderDto> HandleAsync(LdapProviderInput input, CancellationToken cancellationToken)
    {
        await ldapValidator.ValidateAndThrowAsync(input, cancellationToken);
        var secret = Protect(input.BindPassword, nameof(input.BindPassword));
        return await AddAsync(AuthProvider.CreateLdap(input.DisplayName, input.ToValues(secret), clock.GetUtcNow()), cancellationToken);
    }

    public async Task<AuthProviderDto> HandleAsync(EntraProviderInput input, CancellationToken cancellationToken)
    {
        await entraValidator.ValidateAndThrowAsync(input, cancellationToken);
        var secret = Protect(input.ClientSecret, nameof(input.ClientSecret));
        return await AddAsync(AuthProvider.CreateEntra(input.DisplayName, input.ToValues(secret), clock.GetUtcNow()), cancellationToken);
    }

    public async Task<AuthProviderDto> HandleAsync(OidcProviderInput input, CancellationToken cancellationToken)
    {
        await oidcValidator.ValidateAndThrowAsync(input, cancellationToken);
        var secret = Protect(input.ClientSecret, nameof(input.ClientSecret));
        return await AddAsync(AuthProvider.CreateOidc(input.DisplayName, input.ToValues(secret), clock.GetUtcNow()), cancellationToken);
    }

    private string Protect(string? secret, string field) =>
        string.IsNullOrEmpty(secret) ? throw AuthProviderRules.SecretRequired(field) : secrets.Protect(secret);

    private async Task<AuthProviderDto> AddAsync(AuthProvider provider, CancellationToken cancellationToken)
    {
        await db.RunSerializedAsync(SerializationLocks.AuthProviders, async ct =>
        {
            await store.EnsureNameFreeAsync(provider.DisplayName, except: null, ct);
            provider.MoveTo(await db.AuthProviders.MaxAsync(p => p.DisplayOrder, ct) + 1, clock.GetUtcNow());
            db.AuthProviders.Add(provider);
            audit.Record(AuditActions.AuthProviderCreated, AuditEntityTypes.AuthProvider, provider.Id, newValues: new { provider.Type, provider.DisplayName });
            await db.SaveTranslatingDuplicateAsync(ErrorCodes.AuthProviderNameTaken, AuthProviderStore.NameTakenMessage, ct);
        }, cancellationToken);
        return store.ToDto(provider);
    }
}
