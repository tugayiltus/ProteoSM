using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Abstractions;

/// <summary>
/// Connection to one LDAP provider; its servers are replicas, asked in order. The bind password is already unprotected.
/// <see cref="Timeout"/> limits each step on each server (ADR-0063).
/// </summary>
public sealed record LdapConnectionSettings(
    Guid ProviderId,
    IReadOnlyList<LdapServerAddress> Servers,
    LdapSecurity Security,
    string BaseDn,
    string BindDn,
    string BindPassword,
    string? UserFilter,
    LdapAttributeMap Attributes,
    TimeSpan Timeout)
{
    /// <summary>The stored settings of a provider, ready to connect; null while no bind password is stored.</summary>
    public static LdapConnectionSettings? From(LdapProviderSettings settings, IAuthSecretProtector secrets) =>
        settings.BindPasswordProtected is not { } bindPassword
            ? null
            : new LdapConnectionSettings(
                settings.ProviderId,
                [.. settings.Servers.OrderBy(s => s.Position).Select(s => new LdapServerAddress(s.Host, s.Port))],
                settings.Security,
                settings.BaseDn,
                settings.BindDn,
                secrets.Unprotect(bindPassword),
                settings.UserFilter,
                new LdapAttributeMap(settings.UsernameAttribute, settings.EmailAttribute, settings.FirstNameAttribute, settings.LastNameAttribute, settings.UniqueIdAttribute),
                TimeSpan.FromSeconds(settings.TimeoutSeconds));
}

/// <summary>The outcome of a lookup or a password check.</summary>
public enum LdapStatus
{
    Ok,
    NotFound,
    InvalidCredentials,
    Unavailable,
    CertificateInvalid,
}

/// <summary>The user fields of a directory entry; <see cref="UniqueId"/> never changes or passes to another person.</summary>
public sealed record LdapPerson(string UniqueId, string Email, string FirstName, string LastName);

/// <summary>A user found under the base DN: the entry to bind as and the person it describes.</summary>
public sealed record LdapEntryMatch(LdapStatus Status, string? DistinguishedName, LdapPerson? Person);

/// <summary>A connection test; <see cref="ErrorCode"/> is an <c>ErrorCodes</c> value when it failed.</summary>
public sealed record LdapTestResult(bool Ok, string? ErrorCode);

/// <summary>
/// An LDAP directory in two steps (ADR-0063): find the user by Windows user name or email with the service account, then
/// check the password by binding as that entry. Splitting them lets the caller throttle on the found account, not only on
/// the typed name.
/// </summary>
public interface ILdapDirectory
{
    Task<LdapEntryMatch> FindAsync(LdapConnectionSettings settings, string identifier, CancellationToken cancellationToken);

    Task<LdapStatus> CheckPasswordAsync(LdapConnectionSettings settings, string distinguishedName, string password, CancellationToken cancellationToken);

    /// <summary>Checks every server of the provider; one failure fails the test.</summary>
    Task<LdapTestResult> TestAsync(LdapConnectionSettings settings, CancellationToken cancellationToken);
}
