namespace ProteoSM.Domain.Outages;

/// <summary>An append-only progress entry of an outage. Internal only: employees never see it (ADR-0054).</summary>
public sealed class OutageUpdate
{
    public const int TextMaxLength = 2000;

    private OutageUpdate()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid OutageId { get; private init; }
    public string Text { get; private init; } = string.Empty;
    public Guid AuthorId { get; private init; }
    public DateTimeOffset CreatedAt { get; private init; }

    public static OutageUpdate Create(Outage outage, string text, Guid authorId, DateTimeOffset now)
    {
        outage.EnsureActive();
        outage.Touch(now);
        return new OutageUpdate { OutageId = outage.Id, Text = text.Trim(), AuthorId = authorId, CreatedAt = now };
    }
}
