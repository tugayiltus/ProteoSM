using ProteoSM.Domain.Common;

namespace ProteoSM.Domain.Outages;

public enum OutageStatus
{
    Active,
    Resolved,
}

/// <summary>
/// A critical outage of one service (ADR-0054): who coordinates it, where, an internal note and the line employees may
/// read in an announcement. It groups incidents but never changes them. It is ended, never deleted.
/// </summary>
public sealed class Outage : Entity
{
    public const int NoteMaxLength = 2000;

    /// <summary>The public line goes into an announcement body, so it never exceeds one.</summary>
    public const int PublicTextMaxLength = 1000;

    private Outage()
    {
    }

    public Guid ServiceId { get; private init; }
    public OutageStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; private init; }
    public DateTimeOffset? EndedAt { get; private set; }
    public Guid CoordinatorId { get; private set; }
    public Guid? LocationId { get; private set; }
    public string? InternalNote { get; private set; }
    public string? PublicText { get; private set; }
    public Guid DeclaredById { get; private init; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsActive => Status == OutageStatus.Active;

    public static Outage Declare(
        Guid serviceId, Guid coordinatorId, Guid? locationId, string? internalNote, string? publicText, Guid declaredById, DateTimeOffset now)
    {
        var outage = new Outage { ServiceId = serviceId, Status = OutageStatus.Active, StartedAt = now, DeclaredById = declaredById };
        outage.Apply(coordinatorId, locationId, internalNote, publicText, now);
        return outage;
    }

    public void Edit(Guid coordinatorId, Guid? locationId, string? internalNote, string? publicText, DateTimeOffset now)
    {
        EnsureActive();
        Apply(coordinatorId, locationId, internalNote, publicText, now);
    }

    public void End(DateTimeOffset now)
    {
        EnsureActive();
        Status = OutageStatus.Resolved;
        EndedAt = now;
        UpdatedAt = now;
    }

    /// <summary>An ended outage takes no edit, update entry or link change.</summary>
    public void EnsureActive()
    {
        if (!IsActive)
        {
            throw new DomainException(ErrorCodes.OutageEnded, "The outage has ended.");
        }
    }

    public void Touch(DateTimeOffset now) => UpdatedAt = now;

    private void Apply(Guid coordinatorId, Guid? locationId, string? internalNote, string? publicText, DateTimeOffset now)
    {
        CoordinatorId = coordinatorId;
        LocationId = locationId;
        InternalNote = Clean(internalNote);
        PublicText = Clean(publicText);
        UpdatedAt = now;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
