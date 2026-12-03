using ProteoSM.Domain.Outages;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Outages;

/// <param name="UpdatedAt">The last change: an edit, an update entry or a link change ("Son güncelleme").</param>
public sealed record OutageListItem(
    Guid Id,
    Guid ServiceId,
    string ServiceName,
    OutageStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string CoordinatorName,
    string? LocationName,
    DateTimeOffset UpdatedAt,
    int TicketCount);

public sealed record OutageUpdateItem(Guid Id, string Text, string AuthorName, DateTimeOffset CreatedAt);

/// <summary>A linked incident. Outside the viewer's ticket scope it shows number, subject and status only (ADR-0034).</summary>
public sealed record OutageTicketItem(string Number, string Subject, TicketStatus Status, Priority? Priority, DateTimeOffset LinkedAt, bool CanOpen);

public sealed record OutageDetail(
    Guid Id,
    Guid ServiceId,
    string ServiceName,
    OutageStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    Guid CoordinatorId,
    string CoordinatorName,
    bool CoordinatorIsActive,
    Guid? LocationId,
    string? LocationName,
    string? InternalNote,
    string? PublicText,
    DateTimeOffset UpdatedAt,
    uint Version,
    bool CanWrite,
    IReadOnlyList<OutageUpdateItem> Updates,
    IReadOnlyList<OutageTicketItem> Tickets);

/// <summary>The outage an incident belongs to, as the incident detail shows it to IT staff.</summary>
public sealed record TicketOutageItem(Guid Id, string ServiceName, OutageStatus Status, string CoordinatorName, DateTimeOffset UpdatedAt);
