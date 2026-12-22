using ProteoSM.Domain.Common;

namespace ProteoSM.Domain.Auth;

/// <summary>
/// One way to sign in (ADR-0063). Any number can be enabled at once. A provider is enabled only when its present settings
/// passed a connection test: every settings change raises <see cref="ConfigVersion"/>, a passed test stores that number.
/// </summary>
public sealed class AuthProvider : Entity
{
    /// <summary>The built-in provider for local passwords; the migration creates it and nothing removes it.</summary>
    public static readonly Guid LocalId = new("00000000-0000-7000-8000-0000000010ca");
    public const int NameMaxLength = 100;
    private const int FirstConfigVersion = 1;

    private readonly List<AuthProviderDomain> _domains = [];

    private AuthProvider()
    {
    }

    public AuthProviderType Type { get; private init; }
    public string DisplayName { get; private set; } = string.Empty;
    public bool IsEnabled { get; private set; }
    public int DisplayOrder { get; private set; }
    public int ConfigVersion { get; private set; } = FirstConfigVersion;
    public int? TestedVersion { get; private set; }
    public DateTimeOffset? LastTestAt { get; private set; }
    public string? LastTestError { get; private set; }
    public DateTimeOffset? LastSuccessfulTestAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private init; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public LdapProviderSettings? Ldap { get; private set; }
    public OidcProviderSettings? Oidc { get; private set; }
    /// <summary>Email domains that lead to this provider. At most one provider is the default of a domain.</summary>
    public IReadOnlyList<AuthProviderDomain> Domains => _domains;

    public bool IsTested => Type == AuthProviderType.Local || TestedVersion == ConfigVersion;

    public static AuthProvider CreateLdap(string displayName, LdapProviderValues values, DateTimeOffset now)
    {
        var provider = Create(AuthProviderType.Ldap, displayName, now);
        provider.Ldap = LdapProviderSettings.Create(provider.Id, values);
        return provider;
    }

    public static AuthProvider CreateEntra(string displayName, EntraProviderValues values, DateTimeOffset now)
    {
        var provider = Create(AuthProviderType.Entra, displayName, now);
        provider.Oidc = OidcProviderSettings.Create(provider.Id, values);
        return provider;
    }

    public static AuthProvider CreateOidc(string displayName, OidcProviderValues values, DateTimeOffset now)
    {
        var provider = Create(AuthProviderType.Oidc, displayName, now);
        provider.Oidc = OidcProviderSettings.Create(provider.Id, values);
        return provider;
    }

    public void Rename(string displayName, DateTimeOffset now)
    {
        DisplayName = displayName.Trim();
        UpdatedAt = now;
    }

    public void MoveTo(int displayOrder, DateTimeOffset now)
    {
        DisplayOrder = displayOrder;
        UpdatedAt = now;
    }

    public void UpdateLdap(LdapProviderValues values, DateTimeOffset now)
    {
        Require(Ldap).Apply(values);
        SettingsChanged(now);
    }

    public void UpdateEntra(EntraProviderValues values, DateTimeOffset now)
    {
        Require(Type == AuthProviderType.Entra ? Oidc : null).Apply(values);
        SettingsChanged(now);
    }

    public void UpdateOidc(OidcProviderValues values, DateTimeOffset now)
    {
        Require(Type == AuthProviderType.Oidc ? Oidc : null).Apply(values);
        SettingsChanged(now);
    }

    /// <summary>
    /// Replaces the domain list. The default provider of a domain gets its users automatically; any other mapping is an
    /// alternative an admin has authorised for that domain (ADR-0063).
    /// </summary>
    public void SetDomains(IReadOnlyList<ProviderDomainValue> domains, DateTimeOffset now)
    {
        var wanted = domains
            .GroupBy(d => EmailDomain.Normalize(d.Domain) ?? throw new DomainException(ErrorCodes.AuthProviderDomainInvalid, "This is not a valid email domain."), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Any(d => d.IsDefault), StringComparer.Ordinal);
        _domains.RemoveAll(d => !wanted.ContainsKey(d.Domain));
        foreach (var (domain, isDefault) in wanted)
        {
            if (_domains.Find(d => d.Domain == domain) is { } kept)
            {
                kept.IsDefault = isDefault;
            }
            else
            {
                _domains.Add(AuthProviderDomain.Create(Id, domain, isDefault));
            }
        }

        UpdatedAt = now;
    }

    /// <summary>A failed test also takes back an earlier approval of the same settings.</summary>
    public void RecordTest(bool ok, string? errorCode, DateTimeOffset now)
    {
        LastTestAt = now;
        LastTestError = ok ? null : errorCode;
        TestedVersion = ok ? ConfigVersion : null;
        LastSuccessfulTestAt = ok ? now : LastSuccessfulTestAt;
    }

    public void Enable(DateTimeOffset now)
    {
        if (!IsTested)
        {
            throw new DomainException(ErrorCodes.AuthProviderNotTested, "The settings of this provider have not passed a connection test.");
        }

        IsEnabled = true;
        UpdatedAt = now;
    }

    public void Disable(DateTimeOffset now)
    {
        IsEnabled = false;
        UpdatedAt = now;
    }

    private static AuthProvider Create(AuthProviderType type, string displayName, DateTimeOffset now) =>
        new() { Type = type, DisplayName = displayName.Trim(), CreatedAt = now, UpdatedAt = now };

    private T Require<T>(T? settings)
        where T : class =>
        settings ?? throw new InvalidOperationException($"Provider {Id} is of type {Type} and has no such settings.");

    private void SettingsChanged(DateTimeOffset now)
    {
        ConfigVersion++;
        UpdatedAt = now;
    }
}

/// <summary>An email domain that leads to one provider, in the form of <see cref="EmailDomain.Normalize"/>.</summary>
public sealed class AuthProviderDomain
{
    private AuthProviderDomain()
    {
    }

    public string Domain { get; private init; } = string.Empty;
    public Guid ProviderId { get; private init; }

    /// <summary>At most one provider per domain; the others are alternatives the user may pick by hand.</summary>
    public bool IsDefault { get; internal set; }

    internal static AuthProviderDomain Create(Guid providerId, string domain, bool isDefault) =>
        new() { ProviderId = providerId, Domain = domain, IsDefault = isDefault };
}

public sealed record ProviderDomainValue(string Domain, bool IsDefault);
