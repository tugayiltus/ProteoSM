using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary>A login provider as the admin sees it; a secret is only "stored" or "not stored" (ADR-0063).</summary>
public sealed record AuthProviderDto(
    Guid Id,
    AuthProviderType Type,
    string DisplayName,
    bool IsEnabled,
    bool IsTested,
    DateTimeOffset? LastTestAt,
    string? LastTestError,
    DateTimeOffset? LastSuccessfulTestAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ProviderDomainValue> Domains,
    LdapProviderDto? Ldap,
    EntraProviderDto? Entra,
    OidcProviderDto? Oidc,
    string? RedirectUri,
    uint Version);

public sealed record LdapProviderDto(
    IReadOnlyList<LdapServerAddress> Servers,
    LdapSecurity Security,
    string BaseDn,
    string BindDn,
    bool HasBindPassword,
    string? UserFilter,
    string UsernameAttribute,
    string EmailAttribute,
    string FirstNameAttribute,
    string LastNameAttribute,
    string UniqueIdAttribute,
    int TimeoutSeconds);

public sealed record EntraProviderDto(string TenantId, string ClientId, bool HasClientSecret);

public sealed record OidcProviderDto(
    string Authority,
    string? DiscoveryUrl,
    string ClientId,
    bool HasClientSecret,
    IReadOnlyList<string> Scopes,
    string UsernameClaim,
    string EmailClaim,
    string FirstNameClaim,
    string LastNameClaim,
    bool RequireVerifiedEmail);

internal static class AuthProviderMapping
{
    public static AuthProviderDto ToDto(AuthProvider provider, string publicBaseUrl) => new(
        provider.Id,
        provider.Type,
        provider.DisplayName,
        provider.IsEnabled,
        provider.IsTested,
        provider.LastTestAt,
        provider.LastTestError,
        provider.LastSuccessfulTestAt,
        provider.UpdatedAt,
        ToValues(provider),
        provider.Ldap is { } ldap ? ToDto(ldap) : null,
        provider is { Type: AuthProviderType.Entra, Oidc: { } entra } ? new EntraProviderDto(entra.TenantId ?? string.Empty, entra.ClientId, entra.ClientSecretProtected is not null) : null,
        provider is { Type: AuthProviderType.Oidc, Oidc: { } oidc } ? ToDto(oidc) : null,
        provider.Oidc is { } client ? publicBaseUrl.TrimEnd('/') + OidcSchemes.CallbackPathFor(client) : null,
        provider.Version);

    public static List<ProviderDomainValue> ToValues(AuthProvider provider) =>
        [.. provider.Domains.OrderBy(d => d.Domain, StringComparer.Ordinal).Select(d => new ProviderDomainValue(d.Domain, d.IsDefault))];

    public static IEnumerable<LdapServerAddress> ServersOf(LdapProviderSettings ldap) =>
        ldap.Servers.OrderBy(s => s.Position).Select(s => new LdapServerAddress(s.Host, s.Port));

    private static LdapProviderDto ToDto(LdapProviderSettings ldap) => new(
        [.. ServersOf(ldap)], ldap.Security, ldap.BaseDn, ldap.BindDn, ldap.BindPasswordProtected is not null, ldap.UserFilter,
        ldap.UsernameAttribute, ldap.EmailAttribute, ldap.FirstNameAttribute, ldap.LastNameAttribute, ldap.UniqueIdAttribute, ldap.TimeoutSeconds);

    private static OidcProviderDto ToDto(OidcProviderSettings oidc) => new(
        oidc.Authority, oidc.DiscoveryUrl, oidc.ClientId, oidc.ClientSecretProtected is not null, oidc.Scopes,
        oidc.UsernameClaim, oidc.EmailClaim, oidc.FirstNameClaim, oidc.LastNameClaim, oidc.RequireVerifiedEmail);
}
