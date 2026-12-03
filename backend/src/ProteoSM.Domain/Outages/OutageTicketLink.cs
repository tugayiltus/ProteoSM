using ProteoSM.Domain.Common;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Domain.Outages;

/// <summary>
/// Outage ↔ incident link. An incident belongs to at most one outage. The link groups only: it never changes the
/// ticket's status, SLA, team or version (ADR-0054).
/// </summary>
public sealed class OutageTicketLink
{
    private OutageTicketLink()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid OutageId { get; private init; }
    public Guid TicketId { get; private init; }
    public Guid CreatedById { get; private init; }
    public DateTimeOffset CreatedAt { get; private init; }

    public static OutageTicketLink Create(Outage outage, Guid ticketId, TicketKind ticketKind, Guid createdById, DateTimeOffset now)
    {
        outage.EnsureActive();
        if (ticketKind != TicketKind.Incident)
        {
            throw new DomainException(ErrorCodes.OutageTicketNotIncident, "Only an incident can be linked to an outage.");
        }

        outage.Touch(now);
        return new OutageTicketLink { OutageId = outage.Id, TicketId = ticketId, CreatedById = createdById, CreatedAt = now };
    }
}
