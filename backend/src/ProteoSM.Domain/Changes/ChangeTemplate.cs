using ProteoSM.Domain.Common;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Domain.Changes;

/// <summary>One task title of a template with the phase its task goes into.</summary>
public sealed record ChangeTemplateTaskDraft(ChangePhase Phase, string Title);

/// <summary>What an admin enters for a change template.</summary>
public sealed record ChangeTemplateDraft(
    string Name, Guid? OwnerTeamId, Level Risk, Level Impact, Guid? ServiceId,
    string? ImplementationPlan, string? VerificationPlan, string? BackoutPlan, IReadOnlyList<ChangeTemplateTaskDraft> Tasks);

/// <summary>
/// A starting text for a recurring change (ADR-0055). A new change copies it once; later template edits never reach
/// that change. A template never skips approval. It is deactivated, never deleted.
/// </summary>
public sealed class ChangeTemplate : Entity
{
    public const int NameMaxLength = 150;
    public const int MaxTasks = 20;

    private readonly List<ChangeTemplateTask> tasks = [];

    private ChangeTemplate()
    {
    }

    public string Name { get; private set; } = string.Empty;
    public Guid? OwnerTeamId { get; private set; }
    public Level Risk { get; private set; }
    public Level Impact { get; private set; }
    public Guid? ServiceId { get; private set; }
    public string? ImplementationPlan { get; private set; }
    public string? VerificationPlan { get; private set; }
    public string? BackoutPlan { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>Counts edits; a change keeps the revision it was made from.</summary>
    public int Revision { get; private set; }
    public DateTimeOffset CreatedAt { get; private init; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<ChangeTemplateTask> Tasks => tasks;

    public static ChangeTemplate Create(ChangeTemplateDraft draft, DateTimeOffset now)
    {
        var template = new ChangeTemplate { IsActive = true, CreatedAt = now };
        template.Apply(draft, now);
        return template;
    }

    public void Update(ChangeTemplateDraft draft, bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        Apply(draft, now);
    }

    private void Apply(ChangeTemplateDraft draft, DateTimeOffset now)
    {
        Name = draft.Name.Trim();
        OwnerTeamId = draft.OwnerTeamId;
        Risk = draft.Risk;
        Impact = draft.Impact;
        ServiceId = draft.ServiceId;
        ImplementationPlan = Clean(draft.ImplementationPlan);
        VerificationPlan = Clean(draft.VerificationPlan);
        BackoutPlan = Clean(draft.BackoutPlan);
        tasks.Clear();
        tasks.AddRange(draft.Tasks.Select((t, index) => new ChangeTemplateTask(t.Phase, t.Title.Trim(), index)));
        Revision++;
        UpdatedAt = now;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>A task title of a template, kept in its list order.</summary>
public sealed class ChangeTemplateTask
{
    internal ChangeTemplateTask(ChangePhase phase, string title, int position)
    {
        Phase = phase;
        Title = title;
        Position = position;
    }

    private ChangeTemplateTask()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public ChangePhase Phase { get; private init; }
    public string Title { get; private init; } = string.Empty;
    public int Position { get; private init; }
}
