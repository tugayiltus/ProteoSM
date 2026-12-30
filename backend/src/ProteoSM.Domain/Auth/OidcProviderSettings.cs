namespace ProteoSM.Domain.Auth;

/// <summary>Which claim holds each user field.</summary>
public sealed record OidcClaimMap(string Username, string Email, string FirstName, string LastName)
{
    public static readonly OidcClaimMap Standard = new("preferred_username", "email", "given_name", "family_name");
}

/// <summary>New settings of a standard OpenID Connect provider; a null secret keeps the stored one.</summary>
public sealed record OidcProviderValues(
    string Authority,
    string? DiscoveryUrl,
    string ClientId,
    string? ProtectedClientSecret,
    IReadOnlyList<string> Scopes,
    OidcClaimMap Claims,
    bool RequireVerifiedEmail);

/// <summary>New settings of a Microsoft Entra tenant; a null secret keeps the stored one.</summary>
public sealed record EntraProviderValues(string TenantId, string ClientId, string? ProtectedClientSecret);

/// <summary>The client registration of one OpenID Connect provider, Microsoft Entra included (ADR-0063).</summary>
public sealed class OidcProviderSettings
{
    public const int TextMaxLength = 512;
    public const int ClaimMaxLength = 200;
    public static readonly IReadOnlyList<string> DefaultScopes = ["openid", "profile", "email"];

    private OidcProviderSettings()
    {
    }

    public Guid ProviderId { get; private init; }
    /// <summary>Set for Microsoft Entra only; its authority follows from the tenant.</summary>
    public string? TenantId { get; private set; }
    /// <summary>Empty for Microsoft Entra.</summary>
    public string Authority { get; private set; } = string.Empty;
    public string? DiscoveryUrl { get; private set; }
    public string ClientId { get; private set; } = string.Empty;
    public string? ClientSecretProtected { get; private set; }
    public List<string> Scopes { get; private set; } = [];
    public string UsernameClaim { get; private set; } = string.Empty;
    public string EmailClaim { get; private set; } = string.Empty;
    public string FirstNameClaim { get; private set; } = string.Empty;
    public string LastNameClaim { get; private set; } = string.Empty;
    public bool RequireVerifiedEmail { get; private set; }
    /// <summary>True for the provider taken over from ADR-0030: its registration in Entra knows only the old redirect URI.</summary>
    public bool UsesLegacyCallback { get; private init; }

    internal static OidcProviderSettings Create(Guid providerId, OidcProviderValues values)
    {
        var settings = new OidcProviderSettings { ProviderId = providerId };
        settings.Apply(values);
        return settings;
    }

    internal static OidcProviderSettings Create(Guid providerId, EntraProviderValues values)
    {
        var settings = new OidcProviderSettings { ProviderId = providerId };
        settings.Apply(values);
        return settings;
    }

    internal void Apply(OidcProviderValues values)
    {
        Authority = values.Authority.Trim();
        DiscoveryUrl = string.IsNullOrWhiteSpace(values.DiscoveryUrl) ? null : values.DiscoveryUrl.Trim();
        ApplyClient(values.ClientId, values.ProtectedClientSecret, values.Scopes, values.Claims, values.RequireVerifiedEmail);
    }

    /// <summary>Entra names the account in <c>preferred_username</c>; its <c>email</c> claim is not verified and is never read.</summary>
    internal void Apply(EntraProviderValues values)
    {
        TenantId = values.TenantId.Trim();
        ApplyClient(values.ClientId, values.ProtectedClientSecret, DefaultScopes, OidcClaimMap.Standard with { Email = OidcClaimMap.Standard.Username }, requireVerifiedEmail: false);
    }

    private void ApplyClient(string clientId, string? protectedSecret, IReadOnlyList<string> scopes, OidcClaimMap claims, bool requireVerifiedEmail)
    {
        ClientId = clientId.Trim();
        ClientSecretProtected = protectedSecret ?? ClientSecretProtected;
        Scopes = [.. scopes.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal)];
        UsernameClaim = claims.Username.Trim();
        EmailClaim = claims.Email.Trim();
        FirstNameClaim = claims.FirstName.Trim();
        LastNameClaim = claims.LastName.Trim();
        RequireVerifiedEmail = requireVerifiedEmail;
    }
}
