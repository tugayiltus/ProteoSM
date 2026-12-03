using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Organization;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Outages;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Outages;

/// <param name="CoordinatorId">Null: the declarer coordinates.</param>
/// <param name="TicketNumber">Incident declared from; it becomes the first linked record.</param>
public sealed record DeclareOutageCommand(
    Guid ServiceId, Guid? CoordinatorId, Guid? LocationId, string? InternalNote, string? PublicText, string? TicketNumber);

public sealed record ListOutagesQuery(OutageStatus? Status, Guid? ServiceId);

public sealed record GetOutageQuery(Guid Id);

public sealed record EditOutageCommand(Guid Id, uint Version, Guid CoordinatorId, Guid? LocationId, string? InternalNote, string? PublicText);

public sealed record AddOutageUpdateCommand(Guid Id, string Text);

public sealed record LinkOutageTicketCommand(Guid Id, string TicketNumber);

public sealed record UnlinkOutageTicketCommand(Guid Id, string TicketNumber);

public sealed record EndOutageCommand(Guid Id, uint Version);

public sealed record GetTicketOutageQuery(string Number);

internal sealed class DeclareOutageValidator : AbstractValidator<DeclareOutageCommand>
{
    public DeclareOutageValidator()
    {
        RuleFor(c => c.ServiceId).NotEmpty();
        RuleFor(c => c.InternalNote).MaximumLength(Outage.NoteMaxLength);
        RuleFor(c => c.PublicText).MaximumLength(Outage.PublicTextMaxLength);
        RuleFor(c => c.TicketNumber).NotEmpty().MaximumLength(TicketNumber.MaxLength).When(c => c.TicketNumber is not null);
    }
}

internal sealed class EditOutageValidator : AbstractValidator<EditOutageCommand>
{
    public EditOutageValidator()
    {
        RuleFor(c => c.CoordinatorId).NotEmpty();
        RuleFor(c => c.InternalNote).MaximumLength(Outage.NoteMaxLength);
        RuleFor(c => c.PublicText).MaximumLength(Outage.PublicTextMaxLength);
    }
}

internal sealed class AddOutageUpdateValidator : AbstractValidator<AddOutageUpdateCommand>
{
    public AddOutageUpdateValidator() => RuleFor(c => c.Text).NotEmpty().MaximumLength(OutageUpdate.TextMaxLength);
}

internal sealed class LinkOutageTicketValidator : AbstractValidator<LinkOutageTicketCommand>
{
    public LinkOutageTicketValidator() => RuleFor(c => c.TicketNumber).NotEmpty().MaximumLength(TicketNumber.MaxLength);
}

/// <summary>
/// IT staff or an admin declare an outage on an active service, optionally from an incident they may work, which becomes
/// the first linked record. One active outage per service (ADR-0054).
/// </summary>
public sealed class DeclareOutageHandler(
    IAppDbContext db, IValidator<DeclareOutageCommand> validator, OutageScope scope, TicketScope tickets, OrganizationReferences references,
    IAuditLog audit, TimeProvider clock)
{
    public async Task<OutageDetail> HandleAsync(DeclareOutageCommand command, CancellationToken cancellationToken)
    {
        var viewer = await scope.StaffViewerAsync(cancellationToken);
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var service = await db.Services.AsNoTracking().SingleOrDefaultAsync(s => s.Id == command.ServiceId, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.Service);
        if (!service.IsActive)
        {
            throw new DomainException(ErrorCodes.ServiceInactive, "The service is inactive.");
        }

        var coordinatorId = command.CoordinatorId ?? viewer.UserId;
        await OutageRules.EnsureCoordinatorAsync(db, coordinatorId, cancellationToken);
        await OutageRules.EnsureLocationAsync(references, command.LocationId, cancellationToken);

        Outage? outage = null;
        await db.RunSerializedAsync(SerializationLocks.OutageLink, async ct =>
        {
            Ticket? incident = null;
            if (command.TicketNumber is { } number)
            {
                incident = await OutageRules.FindVisibleTicketAsync(tickets, viewer, number, ct);
                if (!viewer.AsTicketViewer().CanWork(incident))
                {
                    throw new ForbiddenException();
                }
            }

            if (await db.Outages.AnyAsync(o => o.ServiceId == service.Id && o.Status == OutageStatus.Active, ct))
            {
                throw new DomainException(ErrorCodes.OutageAlreadyActive, OutageRules.AlreadyActiveMessage);
            }

            var now = clock.GetUtcNow();
            outage = Outage.Declare(service.Id, coordinatorId, command.LocationId, command.InternalNote, command.PublicText, viewer.UserId, now);
            db.Outages.Add(outage);
            audit.Record(
                AuditActions.OutageDeclared, AuditEntityTypes.Outage, outage.Id,
                newValues: new { outage.ServiceId, outage.CoordinatorId, outage.LocationId, ticketNumber = incident?.Number });
            if (incident is not null)
            {
                await OutageRules.AddIncidentAsync(db, audit, outage, incident, viewer.UserId, now, ct);
            }

            await db.SaveTranslatingDuplicateAsync(ErrorCodes.OutageAlreadyActive, OutageRules.AlreadyActiveMessage, ct);
            if (incident is not null)
            {
                await TicketActivity.TouchAsync(db, incident.Id, now, ct);
            }
        }, cancellationToken);
        return await OutageQueries.DetailAsync(db, tickets, viewer, outage!.Id, cancellationToken);
    }
}

/// <summary>Outages for IT staff, active first then newest; employees get not found.</summary>
public sealed class ListOutagesHandler(IAppDbContext db, OutageScope scope)
{
    public async Task<IReadOnlyList<OutageListItem>> HandleAsync(ListOutagesQuery query, CancellationToken cancellationToken)
    {
        await scope.StaffViewerAsync(cancellationToken);
        var outages = db.Outages.AsNoTracking();
        if (query.Status is { } status)
        {
            outages = outages.Where(o => o.Status == status);
        }

        if (query.ServiceId is { } serviceId)
        {
            outages = outages.Where(o => o.ServiceId == serviceId);
        }

        return await OutageQueries.Items(db, outages).Take(OutageQueries.ListLimit).ToListAsync(cancellationToken);
    }
}

public sealed class GetOutageHandler(IAppDbContext db, OutageScope scope, TicketScope tickets)
{
    public async Task<OutageDetail> HandleAsync(GetOutageQuery query, CancellationToken cancellationToken)
    {
        var viewer = await scope.StaffViewerAsync(cancellationToken);
        return await OutageQueries.DetailAsync(db, tickets, viewer, query.Id, cancellationToken);
    }
}

/// <summary>Changes the coordinator, location, internal note and public line of an active outage.</summary>
public sealed class EditOutageHandler(
    IAppDbContext db, IValidator<EditOutageCommand> validator, OutageScope scope, TicketScope tickets, OrganizationReferences references,
    IAuditLog audit, TimeProvider clock)
{
    public async Task<OutageDetail> HandleAsync(EditOutageCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var (outage, viewer) = await scope.LoadForWriteAsync(command.Id, cancellationToken);
        db.SetExpectedVersion(outage, command.Version);
        if (command.CoordinatorId != outage.CoordinatorId)
        {
            await OutageRules.EnsureCoordinatorAsync(db, command.CoordinatorId, cancellationToken);
        }

        if (command.LocationId != outage.LocationId)
        {
            await OutageRules.EnsureLocationAsync(references, command.LocationId, cancellationToken);
        }

        var before = new { outage.CoordinatorId, outage.LocationId, outage.InternalNote, outage.PublicText };
        outage.Edit(command.CoordinatorId, command.LocationId, command.InternalNote, command.PublicText, clock.GetUtcNow());
        audit.Record(
            AuditActions.OutageUpdated, AuditEntityTypes.Outage, outage.Id, before,
            new { outage.CoordinatorId, outage.LocationId, outage.InternalNote, outage.PublicText });
        await db.SaveChangesAsync(cancellationToken);
        return await OutageQueries.DetailAsync(db, tickets, viewer, outage.Id, cancellationToken);
    }
}

/// <summary>Adds an internal progress entry; entries are never edited or deleted.</summary>
public sealed class AddOutageUpdateHandler(
    IAppDbContext db, IValidator<AddOutageUpdateCommand> validator, OutageScope scope, TicketScope tickets, IAuditLog audit, TimeProvider clock)
{
    public async Task<OutageDetail> HandleAsync(AddOutageUpdateCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var (outage, viewer) = await scope.LoadForWriteAsync(command.Id, cancellationToken);
        var entry = OutageUpdate.Create(outage, command.Text, viewer.UserId, clock.GetUtcNow());
        db.OutageUpdates.Add(entry);
        audit.Record(AuditActions.OutageNoteAdded, AuditEntityTypes.Outage, outage.Id, newValues: new { entryId = entry.Id });
        await db.SaveChangesAsync(cancellationToken);
        return await OutageQueries.DetailAsync(db, tickets, viewer, outage.Id, cancellationToken);
    }
}

/// <summary>Links an incident to an active outage; the incident itself does not change (ADR-0054).</summary>
public sealed class LinkOutageTicketHandler(
    IAppDbContext db, IValidator<LinkOutageTicketCommand> validator, OutageScope scope, TicketScope tickets, IAuditLog audit, TimeProvider clock)
{
    public async Task<OutageDetail> HandleAsync(LinkOutageTicketCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        OutageViewer? viewer = null;
        await db.RunSerializedAsync(SerializationLocks.OutageLink, async ct =>
        {
            var (outage, ownerTeamId, outageViewer) = await scope.LoadAsync(command.Id, ct);
            viewer = outageViewer;
            var ticket = await OutageRules.FindVisibleTicketAsync(tickets, outageViewer, command.TicketNumber, ct);
            OutageRules.EnsureMayLink(outageViewer, outage, ownerTeamId, ticket);
            var now = clock.GetUtcNow();
            await OutageRules.AddIncidentAsync(db, audit, outage, ticket, outageViewer.UserId, now, ct);
            await db.SaveTranslatingDuplicateAsync(ErrorCodes.OutageTicketAlreadyLinked, OutageRules.AlreadyLinkedMessage, ct);
            await TicketActivity.TouchAsync(db, ticket.Id, now, ct);
        }, cancellationToken);
        return await OutageQueries.DetailAsync(db, tickets, viewer!, command.Id, cancellationToken);
    }
}

/// <summary>Removes an incident from an active outage.</summary>
public sealed class UnlinkOutageTicketHandler(IAppDbContext db, OutageScope scope, TicketScope tickets, IAuditLog audit, TimeProvider clock)
{
    public async Task<OutageDetail> HandleAsync(UnlinkOutageTicketCommand command, CancellationToken cancellationToken)
    {
        OutageViewer? viewer = null;
        await db.RunSerializedAsync(SerializationLocks.OutageLink, async ct =>
        {
            var (outage, ownerTeamId, outageViewer) = await scope.LoadAsync(command.Id, ct);
            viewer = outageViewer;
            var ticket = await OutageRules.FindVisibleTicketAsync(tickets, outageViewer, command.TicketNumber, ct);
            OutageRules.EnsureMayLink(outageViewer, outage, ownerTeamId, ticket);
            outage.EnsureActive();
            var link = await db.OutageTicketLinks.SingleOrDefaultAsync(l => l.OutageId == outage.Id && l.TicketId == ticket.Id, ct)
                ?? throw new NotFoundException(AuditEntityTypes.Ticket);
            var now = clock.GetUtcNow();
            db.OutageTicketLinks.Remove(link);
            outage.Touch(now);
            var data = new { ticketNumber = ticket.Number, outageId = outage.Id };
            TicketTimeline.Record(db, ticket, TicketEventKind.OutageUnlinked, Visibility.Internal, outageViewer.UserId, now, data);
            audit.Record(AuditActions.OutageTicketUnlinked, AuditEntityTypes.Outage, outage.Id, oldValues: data);
            await db.SaveChangesAsync(ct);
            await TicketActivity.TouchAsync(db, ticket.Id, now, ct);
        }, cancellationToken);
        return await OutageQueries.DetailAsync(db, tickets, viewer!, command.Id, cancellationToken);
    }
}

/// <summary>Ends an outage. Linked incidents stay as they are: grouping only, no resolution is passed on (ADR-0054).</summary>
public sealed class EndOutageHandler(IAppDbContext db, OutageScope scope, TicketScope tickets, IAuditLog audit, TimeProvider clock)
{
    public async Task<OutageDetail> HandleAsync(EndOutageCommand command, CancellationToken cancellationToken)
    {
        var (outage, viewer) = await scope.LoadForWriteAsync(command.Id, cancellationToken);
        db.SetExpectedVersion(outage, command.Version);
        outage.End(clock.GetUtcNow());
        audit.Record(AuditActions.OutageEnded, AuditEntityTypes.Outage, outage.Id, newValues: new { outage.EndedAt });
        await db.SaveChangesAsync(cancellationToken);
        return await OutageQueries.DetailAsync(db, tickets, viewer, outage.Id, cancellationToken);
    }
}

/// <summary>The outage of an incident, for IT staff in the incident's scope; employees get not found.</summary>
public sealed class GetTicketOutageHandler(IAppDbContext db, TicketScope tickets)
{
    private const string NameSeparator = " ";

    public async Task<TicketOutageItem?> HandleAsync(GetTicketOutageQuery query, CancellationToken cancellationToken)
    {
        var (ticket, viewer) = await tickets.LoadAsync(query.Number, cancellationToken);
        if (!viewer.SeesInternal)
        {
            throw new NotFoundException(AuditEntityTypes.Ticket);
        }

        return await (
            from l in db.OutageTicketLinks.AsNoTracking()
            join o in db.Outages on l.OutageId equals o.Id
            join s in db.Services on o.ServiceId equals s.Id
            join c in db.Users on o.CoordinatorId equals c.Id
            where l.TicketId == ticket.Id
            select new TicketOutageItem(o.Id, s.Name, o.Status, c.FirstName + NameSeparator + c.LastName, o.UpdatedAt)).SingleOrDefaultAsync(cancellationToken);
    }
}
