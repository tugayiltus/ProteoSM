using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ProteoSM.Domain.Email;

/// <summary>
/// The text rules the inbound mail reader applies to one message (ADR-0056). Header names are matched without case; the
/// caller joins repeated headers with a line break.
/// </summary>
public static partial class InboundMailRules
{
    public const string AutoSubmittedHeader = "Auto-Submitted";
    public const string AutoReplyHeader = "X-Autoreply";
    public const string AutoRespondHeader = "X-Autorespond";
    public const string PrecedenceHeader = "Precedence";
    public const string ListIdHeader = "List-Id";
    public const string ReturnPathHeader = "Return-Path";
    public const string AuthenticationResultsHeader = "Authentication-Results";

    private const string AutoSubmittedNo = "no";
    private const string EmptyReturnPath = "<>";
    private const string UidKeyPrefix = "uid:";
    private const string HashKeyPrefix = "sha256:";
    private static readonly string[] BulkPrecedence = ["bulk", "junk", "list"];
    private static readonly string[] BounceLocalParts = ["mailer-daemon", "postmaster"];

    /// <summary>Auto replies, bounces and list mail: answering them could start a mail loop.</summary>
    public static bool IsAutoReply(IReadOnlyDictionary<string, string> headers, string fromAddress)
    {
        if (headers.TryGetValue(AutoSubmittedHeader, out var submitted) && !submitted.Trim().Equals(AutoSubmittedNo, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (headers.ContainsKey(AutoReplyHeader) || headers.ContainsKey(AutoRespondHeader) || headers.ContainsKey(ListIdHeader))
        {
            return true;
        }

        if (headers.TryGetValue(PrecedenceHeader, out var precedence) && BulkPrecedence.Contains(precedence.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        if (headers.TryGetValue(ReturnPathHeader, out var returnPath) && returnPath.Trim() == EmptyReturnPath)
        {
            return true;
        }

        var at = fromAddress.IndexOf('@', StringComparison.Ordinal);
        var localPart = at < 0 ? fromAddress : fromAddress[..at];
        return BounceLocalParts.Contains(localPart.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Only an explicit failure counts. Most relays add no result at all, and a soft fail or none says nothing reliable
    /// about the sender.
    /// </summary>
    public static bool IsSuspicious(IReadOnlyDictionary<string, string> headers) =>
        headers.TryGetValue(AuthenticationResultsHeader, out var results) && FailedAuthentication().IsMatch(results);

    /// <summary>The first ticket number in the subject, in upper case, or null.</summary>
    public static string? FindTicketNumber(string subject)
    {
        var match = TicketNumberInText().Match(subject);
        return match.Success ? match.Value.ToUpperInvariant() : null;
    }

    /// <summary>
    /// Keeps the lines before the first quote marker or signature delimiter. The rule is conservative: it cuts at known
    /// markers only, so an unknown client format keeps too much text, never too little.
    /// </summary>
    public static string CutQuoted(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var kept = new StringBuilder();
        foreach (var line in lines)
        {
            if (IsQuoteStart(line))
            {
                break;
            }

            kept.Append(line).Append('\n');
        }

        return kept.ToString().Trim();
    }

    /// <summary>Plain text of an HTML body: no script or style, block ends become line breaks, entities decoded.</summary>
    public static string HtmlToText(string html)
    {
        var text = ScriptOrStyle().Replace(html, string.Empty);
        text = LineBreakTag().Replace(text, "\n");
        text = AnyTag().Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text).Replace(' ', ' ');
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);
        return string.Join('\n', lines);
    }

    /// <summary>
    /// The duplicate key: the <c>Message-ID</c> without angle brackets, else the mailbox UID. A key longer than
    /// <see cref="InboundMessage.KeyMaxLength"/> is replaced by its SHA-256.
    /// </summary>
    public static string MessageKey(string? messageId, uint uidValidity, uint uid)
    {
        var id = messageId?.Trim().Trim('<', '>').Trim();
        if (string.IsNullOrEmpty(id))
        {
            return $"{UidKeyPrefix}{uidValidity}:{uid}";
        }

        return id.Length <= InboundMessage.KeyMaxLength ? id : HashKeyPrefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
    }

    private static bool IsQuoteStart(string line) =>
        line.StartsWith('>') || line == "-- " || QuoteHeader().IsMatch(line);

    [GeneratedRegex(@"\b(spf|dkim|dmarc)\s*=\s*fail\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FailedAuthentication();

    [GeneratedRegex(@"(?<![A-Za-z0-9])(INC|REQ)-[0-9]{4}-[0-9]{6,}(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TicketNumberInText();

    // Gmail and Apple ("On … wrote:"), Turkish Gmail ("… tarihinde … yazdı:"), Outlook ("-----Original Message-----",
    // a line of underscores, a "From:"/"Kimden:" header block).
    [GeneratedRegex(@"^(On\s.+\swrote:\s*$|.+\starihinde\s.+\syazdı:\s*$|-{2,}\s*(Original Message|Özgün İleti|Orijinal ileti)\s*-{2,}|_{10,}\s*$|(From|Kimden):\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuoteHeader();

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"<br\s*/?>|</(p|div|li|tr|h[1-6])\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineBreakTag();

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex AnyTag();
}
