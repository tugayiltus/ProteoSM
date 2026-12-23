using ProteoSM.Domain.Auth;

namespace ProteoSM.Infrastructure.Identity;

/// <summary>Where a provider publishes its metadata, and the rule its issuer must meet (ADR-0063).</summary>
public static class OidcDiscovery
{
    private const string EntraAuthoritySuffix = "/v2.0";
    private const string MetadataSuffix = "/.well-known/openid-configuration";

    public static string AuthorityOf(OidcProviderSettings settings) =>
        settings.TenantId is { } tenant ? $"{EntraConnectionTester.Authority}/{Uri.EscapeDataString(tenant)}{EntraAuthoritySuffix}" : settings.Authority;

    public static string MetadataAddressOf(OidcProviderSettings settings) =>
        settings.DiscoveryUrl ?? AuthorityOf(settings).TrimEnd('/') + MetadataSuffix;

    /// <summary>
    /// The metadata must name the authority the admin typed; otherwise a discovery document could hand the sign-in to
    /// another issuer. Only a slash at the end may differ.
    /// </summary>
    public static bool IssuerMatches(OidcProviderSettings settings, string? issuer) =>
        issuer is not null && string.Equals(issuer.TrimEnd('/'), AuthorityOf(settings).TrimEnd('/'), StringComparison.Ordinal);

    public static bool IsHttps(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
