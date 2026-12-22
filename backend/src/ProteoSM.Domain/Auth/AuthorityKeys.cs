namespace ProteoSM.Domain.Auth;

/// <summary>
/// Names the authority that issued an external id (ADR-0063). Together with the id it identifies one account: an Entra
/// object id counts inside its tenant, a directory id inside its LDAP provider, an OIDC subject inside its issuer.
/// </summary>
public static class AuthorityKeys
{
    public const int MaxLength = 600;
    private const string EntraPrefix = "entra:";
    private const string LdapPrefix = "ldap:";
    private const string OidcPrefix = "oidc:";

    public static string Entra(string tenantId) => EntraPrefix + tenantId.Trim().ToLowerInvariant();

    public static string Ldap(Guid providerId) => LdapPrefix + providerId.ToString();

    /// <summary>The issuer is compared exactly, as OpenID Connect requires.</summary>
    public static string Oidc(string issuer) => OidcPrefix + issuer;
}
