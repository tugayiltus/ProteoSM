using System.Globalization;

namespace ProteoSM.Domain.Auth;

/// <summary>One stored form for email domains: lower-case ASCII (punycode), so two spellings of a domain cannot route to two providers.</summary>
public static class EmailDomain
{
    public const int MaxLength = 253;
    private const char At = '@';
    private const char Dot = '.';

    private static readonly IdnMapping Idn = new() { UseStd3AsciiRules = true };

    /// <summary>The stored form, or null when the text is not a domain name.</summary>
    public static string? Normalize(string domain)
    {
        var text = domain.Trim().TrimStart(At).TrimEnd(Dot).ToLowerInvariant();
        if (!text.Contains(Dot, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var ascii = Idn.GetAscii(text).ToLowerInvariant();
            return ascii.Length <= MaxLength ? ascii : null;
        }
        catch (ArgumentException)
        {
            // IdnMapping has no Try method; this exception is its answer for "not a domain name".
            return null;
        }
    }

    /// <summary>The domain of a typed email or UPN; null for a plain user name.</summary>
    public static string? Of(string identifier)
    {
        var text = identifier.Trim();
        var at = text.LastIndexOf(At);
        return at > 0 ? Normalize(text[(at + 1)..]) : null;
    }
}
