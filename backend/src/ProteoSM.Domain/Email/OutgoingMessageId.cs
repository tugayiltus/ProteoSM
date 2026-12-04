namespace ProteoSM.Domain.Email;

/// <summary>
/// The <c>Message-ID</c> of an outgoing mail is its delivery id at a fixed domain, so a reply's <c>In-Reply-To</c> leads
/// back to the delivery and its ticket without a stored copy (ADR-0056).
/// </summary>
public static class OutgoingMessageId
{
    public const string Domain = "proteosm.mail";

    /// <summary>The id without angle brackets, as MimeKit takes it.</summary>
    public static string For(Guid deliveryId) => $"{deliveryId:D}@{Domain}";

    /// <summary>The delivery ids named in an <c>In-Reply-To</c> or <c>References</c> value, in order.</summary>
    public static IReadOnlyList<Guid> ParseAll(string? headerValue)
    {
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return [];
        }

        var suffix = "@" + Domain;
        var ids = new List<Guid>();
        foreach (var part in headerValue.Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            var id = part.Trim('<', '>');
            if (id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(id[..^suffix.Length], out var deliveryId))
            {
                ids.Add(deliveryId);
            }
        }

        return ids;
    }
}
