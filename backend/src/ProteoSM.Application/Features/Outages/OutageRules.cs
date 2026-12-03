using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Organization;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Outages;
using ProteoSM.Domain.Tickets;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Outages;

internal static class OutageRules
{
    public const string AlreadyActiveMessage = "The service already has an active outage.";
    public const string AlreadyLinkedMessage = "The incident is already linked to an outage.";

    /// <summary>A coordinator is an active IT staff member or admin.</summary>
    public static async Task EnsureCoordinatorAsync(IAppDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.IsActive && u.Role != UserRole.Employee, cancellationToken))
        {
            throw new DomainException(ErrorCodes.OutageCoordinatorNotStaff, "The coordinator must be an active IT staff member or admin.");
        }
    }

    public static Task EnsureLocationAsync(OrganizationReferences references, Guid? locationId, CancellationToken cancellationToken) =>
        references.EnsureActiveAsync(null, locationId, cancellationToken);

    /// <summary>The ticket as the viewer sees it; outside their ticket scope it is not found.</summary>
    public static async Task<Ticket> FindVisibleTicketAsync(TicketScope tickets, OutageViewer viewer, string ticketNumber, CancellationToken cancellationToken)
    {
        var normalized = TicketNumber.Normalize(ticketNumber);
        return await tickets.Visible(viewer.AsTicketViewer()).SingleOrDefaultAsync(t => t.Number == normalized, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.Ticket);
    }

    /// <summary>Links and unlinks are for outage writers and for those who may work the incident (ADR-0034 link rule).</summary>
    public static void EnsureMayLink(OutageViewer viewer, Outage outage, Guid serviceOwnerTeamId, Ticket ticket)
    {
        if (!viewer.CanWrite(outage, serviceOwnerTeamId) && !viewer.AsTicketViewer().CanWork(ticket))
        {
            throw new ForbiddenException();
        }
    }

    /// <summary>
    /// Adds the incident link with its ticket event (internal) and audit. The caller runs under
    /// <see cref="SerializationLocks.OutageLink"/>, saves, then touches the ticket.
    /// </summary>
    public static async Task AddIncidentAsync(
        IAppDbContext db, IAuditLog audit, Outage outage, Ticket ticket, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var link = OutageTicketLink.Create(outage, ticket.Id, ticket.Kind, actorId, now);
        if (await db.OutageTicketLinks.AnyAsync(l => l.TicketId == ticket.Id, cancellationToken))
        {
            throw new DomainException(ErrorCodes.OutageTicketAlreadyLinked, AlreadyLinkedMessage);
        }

        db.OutageTicketLinks.Add(link);
        var data = new { ticketNumber = ticket.Number, outageId = outage.Id };
        TicketTimeline.Record(db, ticket, TicketEventKind.OutageLinked, Visibility.Internal, actorId, now, data);
        audit.Record(AuditActions.OutageTicketLinked, AuditEntityTypes.Outage, outage.Id, newValues: data);
    }
}

internal static class OutageQueries
{
    private const string NameSeparator = " ";
    public const int ListLimit = 100;

    /// <summary>Active first, then newest.</summary>
    public static IQueryable<OutageListItem> Items(IAppDbContext db, IQueryable<Outage> outages) =>
        from o in outages
        join s in db.Services on o.ServiceId equals s.Id
        join c in db.Users on o.CoordinatorId equals c.Id
        orderby o.Status, o.StartedAt descending, o.Id descending
        select new OutageListItem(
            o.Id, o.ServiceId, s.Name, o.Status, o.StartedAt, o.EndedAt,
            c.FirstName + NameSeparator + c.LastName,
            db.Locations.Where(l => l.Id == o.LocationId).Select(l => l.Name).FirstOrDefault(),
            o.UpdatedAt,
            db.OutageTicketLinks.Count(l => l.OutageId == o.Id));

    public static async Task<OutageDetail> DetailAsync(IAppDbContext db, TicketScope tickets, OutageViewer viewer, Guid id, CancellationToken cancellationToken)
    {
        var row = await (
            from o in db.Outages.AsNoTracking()
            join s in db.Services on o.ServiceId equals s.Id
            join c in db.Users on o.CoordinatorId equals c.Id
            where o.Id == id
            select new
            {
                Outage = o,
                ServiceName = s.Name,
                s.OwnerTeamId,
                CoordinatorName = c.FirstName + NameSeparator + c.LastName,
                CoordinatorIsActive = c.IsActive,
                LocationName = db.Locations.Where(l => l.Id == o.LocationId).Select(l => l.Name).FirstOrDefault(),
            }).SingleOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(AuditEntityTypes.Outage);
        var updates = await (
            from u in db.OutageUpdates.AsNoTracking()
            join a in db.Users on u.AuthorId equals a.Id
            where u.OutageId == id
            orderby u.CreatedAt descending, u.Id descending
            select new OutageUpdateItem(u.Id, u.Text, a.FirstName + NameSeparator + a.LastName, u.CreatedAt)).ToListAsync(cancellationToken);
        var openable = tickets.Visible(viewer.AsTicketViewer());
        var linked = await (
            from l in db.OutageTicketLinks.AsNoTracking()
            join t in db.Tickets on l.TicketId equals t.Id
            where l.OutageId == id
            orderby l.CreatedAt descending, l.Id descending
            let canOpen = openable.Any(x => x.Id == t.Id)
            select new OutageTicketItem(t.Number, t.Subject, t.Status, canOpen ? (Priority?)t.Priority : null, l.CreatedAt, canOpen)).ToListAsync(cancellationToken);
        var outage = row.Outage;
        return new OutageDetail(
            outage.Id, outage.ServiceId, row.ServiceName, outage.Status, outage.StartedAt, outage.EndedAt, outage.CoordinatorId, row.CoordinatorName,
            row.CoordinatorIsActive, outage.LocationId, row.LocationName, outage.InternalNote, outage.PublicText, outage.UpdatedAt, outage.Version,
            viewer.CanWrite(outage, row.OwnerTeamId), updates, linked);
    }
}
