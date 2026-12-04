namespace ProteoSM.Domain.Changes;

/// <summary>
/// A follow-up action written when a change closes (ADR-0055). When IT asks for one, a task carries it out; the row
/// keeps that task's id. Rows are never edited after the close.
/// </summary>
public sealed class ChangeFollowUp
{
    /// <summary>The text becomes a task title, so it never exceeds one.</summary>
    public const int TextMaxLength = Tasks.WorkTask.TitleMaxLength;
    public const int MaxPerChange = 10;

    private ChangeFollowUp()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid ChangeId { get; private init; }
    public string Text { get; private init; } = string.Empty;
    public Guid? TaskId { get; private init; }
    public int Position { get; private init; }
    public DateTimeOffset CreatedAt { get; private init; }

    public static ChangeFollowUp Create(Guid changeId, string text, Guid? taskId, int position, DateTimeOffset now) =>
        new() { ChangeId = changeId, Text = text.Trim(), TaskId = taskId, Position = position, CreatedAt = now };
}
