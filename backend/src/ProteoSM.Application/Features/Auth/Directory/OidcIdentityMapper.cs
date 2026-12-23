using System.Security.Claims;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>
/// Reads a verified token of a standard OpenID Connect provider with the claim names of that provider (ADR-0063). The
/// account is the subject inside the issuer. The email decides which account a first sign-in is linked to, so it is used
/// only when the provider says it is verified, unless an admin switched that off. Returns null when a check fails; whether
/// the email domain belongs to the provider is decided by <see cref="DirectorySignInHandler"/>.
/// </summary>
public static class OidcIdentityMapper
{
    public const string IssuerClaim = "iss";
    public const string SubjectClaim = "sub";
    public const string EmailClaim = "email";
    public const string EmailVerifiedClaim = "email_verified";

    public static DirectoryIdentity? Map(ClaimsPrincipal principal, OidcProviderSettings settings)
    {
        var issuer = TokenClaims.Value(principal, IssuerClaim);
        var subject = TokenClaims.Value(principal, SubjectClaim);
        var email = TokenClaims.Value(principal, settings.EmailClaim);
        if (issuer is null || subject is null || email is null || (settings.RequireVerifiedEmail && !(CanBeVerified(settings.EmailClaim) && IsEmailVerified(principal))))
        {
            return null;
        }

        var (first, last) = TokenClaims.Names(principal, settings.FirstNameClaim, settings.LastNameClaim);
        if (first.Length == 0)
        {
            first = TokenClaims.Value(principal, settings.UsernameClaim) ?? string.Empty;
        }

        return new DirectoryIdentity(settings.ProviderId, AuthorityKeys.Oidc(issuer), subject, email, first, last);
    }

    /// <summary>The standard defines "email_verified" for the "email" claim only; it says nothing about any other claim.</summary>
    public static bool CanBeVerified(string? emailClaim) => string.Equals(emailClaim?.Trim(), EmailClaim, StringComparison.Ordinal);

    /// <summary>Some providers send the boolean as text. Two different values count as not verified.</summary>
    private static bool IsEmailVerified(ClaimsPrincipal principal)
    {
        var values = principal.FindAll(EmailVerifiedClaim).ToList();
        return values.Count > 0 && values.TrueForAll(c => string.Equals(c.Value, bool.TrueString, StringComparison.OrdinalIgnoreCase));
    }
}
