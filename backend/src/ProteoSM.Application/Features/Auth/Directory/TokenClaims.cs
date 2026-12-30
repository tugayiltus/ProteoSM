using System.Security.Claims;

namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>Reads the claims of a validated token; an empty claim counts as missing.</summary>
internal static class TokenClaims
{
    private const string NameClaim = "name";
    private const char NameSeparator = ' ';

    public static string? Value(ClaimsPrincipal principal, string type) =>
        principal.FindFirst(type)?.Value is { Length: > 0 } value ? value.Trim() : null;

    /// <summary>First and last name from their own claims, else the display name split at its last space.</summary>
    public static (string First, string Last) Names(ClaimsPrincipal principal, string firstNameClaim, string lastNameClaim)
    {
        if (Value(principal, firstNameClaim) is { } given && Value(principal, lastNameClaim) is { } family)
        {
            return (given, family);
        }

        var display = Value(principal, NameClaim) ?? string.Empty;
        var split = display.LastIndexOf(NameSeparator);
        return split < 0 ? (display, string.Empty) : (display[..split], display[(split + 1)..]);
    }
}
