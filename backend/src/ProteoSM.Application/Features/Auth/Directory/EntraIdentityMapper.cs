using System.Security.Claims;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>
/// Reads a verified Microsoft Entra ID token (ADR-0030). Only members of the configured tenant are accepted: guests from
/// another organization (an <c>idp</c> claim) are refused. The sign-in name (<c>preferred_username</c>, else <c>upn</c>)
/// comes from the tenant's verified domains and is used as the email; the <c>email</c> claim is never used, because it is
/// not verified and could name another person's account (nOAuth). Returns null when any check fails. Whether the email domain
/// belongs to the provider is decided by <see cref="DirectorySignInHandler"/>; that check is what keeps invited guests out,
/// whose sign-in name is their home address.
/// </summary>
public static class EntraIdentityMapper
{
    public const string TenantClaim = "tid";
    public const string ObjectIdClaim = "oid";
    private const string IdentityProviderClaim = "idp";
    /// <summary>Optional claim: 0 member, 1 guest.</summary>
    private const string AccountTypeClaim = "acct";
    private const string GuestAccountType = "1";
    /// <summary>Guest sign-in names carry this marker (<c>name_domain#EXT#@tenant</c>).</summary>
    private const string GuestMarker = "#EXT#";
    private const string TenantIssuerFormat = "https://sts.windows.net/{0}/";
    private const string PreferredUserNameClaim = "preferred_username";
    private const string UpnClaim = "upn";
    private const string GivenNameClaim = "given_name";
    private const string FamilyNameClaim = "family_name";

    public static DirectoryIdentity? Map(ClaimsPrincipal principal, Guid providerId, string configuredTenantId)
    {
        var tenant = TokenClaims.Value(principal, TenantClaim);
        var objectId = TokenClaims.Value(principal, ObjectIdClaim);
        var email = TokenClaims.Value(principal, PreferredUserNameClaim) ?? TokenClaims.Value(principal, UpnClaim);
        var guest = IsGuest(principal, configuredTenantId, email);
        if (tenant is null || !string.Equals(tenant, configuredTenantId, StringComparison.OrdinalIgnoreCase) || objectId is null || email is null || guest)
        {
            return null;
        }

        var (first, last) = TokenClaims.Names(principal, GivenNameClaim, FamilyNameClaim);
        return new DirectoryIdentity(providerId, AuthorityKeys.Entra(configuredTenantId), objectId, email, first, last);
    }

    /// <summary>
    /// A guest is refused whatever the email: an <c>idp</c> other than the tenant's own issuer, <c>acct</c> = 1, or a
    /// <c>#EXT#</c> sign-in name. Configure <c>acct</c> and <c>idp</c> as optional claims in the Entra app for the strictest check.
    /// </summary>
    private static bool IsGuest(ClaimsPrincipal principal, string configuredTenantId, string? email)
    {
        var ownIssuer = string.Format(System.Globalization.CultureInfo.InvariantCulture, TenantIssuerFormat, configuredTenantId);
        var foreignIdp = TokenClaims.Value(principal, IdentityProviderClaim) is { } idp && !string.Equals(idp, ownIssuer, StringComparison.OrdinalIgnoreCase);
        var guestAccount = TokenClaims.Value(principal, AccountTypeClaim) == GuestAccountType;
        var externalName = (email ?? string.Empty).Contains(GuestMarker, StringComparison.OrdinalIgnoreCase)
            || (TokenClaims.Value(principal, UpnClaim) ?? string.Empty).Contains(GuestMarker, StringComparison.OrdinalIgnoreCase);
        return foreignIdp || guestAccount || externalName;
    }
}
