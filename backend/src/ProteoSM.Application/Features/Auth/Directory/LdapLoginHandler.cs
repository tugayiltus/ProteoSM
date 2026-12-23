using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Security;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>A user name or email and the directory password, for the one provider the user signs in with.</summary>
public sealed record LdapLoginCommand(Guid ProviderId, string Identifier, string Password);

internal sealed class LdapLoginValidator : AbstractValidator<LdapLoginCommand>
{
    public LdapLoginValidator()
    {
        RuleFor(c => c.Identifier).NotEmpty().MaximumLength(User.EmailMaxLength);
        RuleFor(c => c.Password).NotEmpty().MaximumLength(PasswordRules.MaxLength);
    }
}

/// <summary>
/// LDAP sign-in at one enabled provider (ADR-0063); the password never goes to another one. Every failure answers like an
/// unknown name; the throttle counts attempts per typed name and per found account, separately for each provider. The directory's answer goes through <see cref="DirectorySignInHandler"/>.
/// </summary>
public sealed class LdapLoginHandler(
    IAppDbContext db,
    IValidator<LdapLoginCommand> validator,
    ILdapDirectory directory,
    ILdapSignInThrottle throttle,
    IAuthSecretProtector secrets,
    DirectorySignInHandler signIn,
    IAuditLog audit,
    TimeProvider clock)
{
    private const string KeyPrefix = "ldap:";
    private const string AccountKeyPrefix = "ldap-account:";

    public async Task<SessionUser> HandleAsync(LdapLoginCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var now = clock.GetUtcNow();
        var identifier = command.Identifier.Trim();
        var provider = await db.AuthProviders.AsNoTracking()
            .Include(p => p.Ldap!.Servers)
            .SingleOrDefaultAsync(p => p.Id == command.ProviderId && p.Type == AuthProviderType.Ldap && p.IsEnabled, cancellationToken);
        if (provider?.Ldap is not { } settings || LdapConnectionSettings.From(settings, secrets) is not { } connection)
        {
            throw new AuthenticationFailedException();
        }

        var key = ThrottleKey(KeyPrefix, provider.Id, identifier.ToLowerInvariant());
        // Count the typed name first, then the found account, so other spellings of one account share its limit.
        if (!await throttle.TryAttemptAsync(key, now, cancellationToken))
        {
            await FailAsync(provider, identifier, cancellationToken);
        }

        var match = await directory.FindAsync(connection, identifier, cancellationToken);
        ThrowIfUnavailable(match.Status);
        if (match.Status != LdapStatus.Ok || match.Person is null || match.DistinguishedName is null)
        {
            await FailAsync(provider, identifier, cancellationToken);
        }

        var person = match.Person!;
        var accountKey = ThrottleKey(AccountKeyPrefix, provider.Id, person.UniqueId);
        if (!await throttle.TryAttemptAsync(accountKey, now, cancellationToken))
        {
            await FailAsync(provider, identifier, cancellationToken);
        }

        var password = await directory.CheckPasswordAsync(connection, match.DistinguishedName!, command.Password, cancellationToken);
        ThrowIfUnavailable(password);
        if (password != LdapStatus.Ok)
        {
            await FailAsync(provider, identifier, cancellationToken);
        }

        await throttle.ResetAsync(key, cancellationToken);
        await throttle.ResetAsync(accountKey, cancellationToken);
        return await signIn.HandleAsync(
            new DirectoryIdentity(provider.Id, AuthorityKeys.Ldap(provider.Id), person.UniqueId, person.Email, person.FirstName, person.LastName), cancellationToken);
    }

    /// <summary>Hashed, because a typed name or an id of the directory can be longer than the key column.</summary>
    private static string ThrottleKey(string prefix, Guid providerId, string value) =>
        $"{prefix}{providerId:N}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)))}";

    /// <summary>An invalid certificate is also "unavailable" for the user; the log names the cause for the admin.</summary>
    private static void ThrowIfUnavailable(LdapStatus status)
    {
        if (status is LdapStatus.Unavailable or LdapStatus.CertificateInvalid)
        {
            throw new DirectoryUnavailableException();
        }
    }

    private async Task FailAsync(AuthProvider provider, string identifier, CancellationToken cancellationToken)
    {
        audit.Record(AuditActions.LoginFailed, AuditEntityTypes.User, entityId: null, newValues: new { Identifier = identifier, Provider = provider.DisplayName, ProviderId = provider.Id });
        await db.SaveChangesAsync(cancellationToken);
        throw new AuthenticationFailedException();
    }
}
