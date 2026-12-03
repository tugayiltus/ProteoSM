using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Sla;
using ProteoSM.Domain.Assets;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Notifications;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Tickets;

/// <param name="AssetId">Optional device the incident is about: any device that is not lost or retired, so a scanned QR label can name it (ADR-0028).</param>
public sealed record CreateIncidentCommand(string Subject, string Description, Guid? CategoryId, Guid? LocationId, Guid? AssetId = null);

/// <summary>New request; <see cref="ServiceOptionId"/> is the employee's shortcut and must belong to the request type (ADR-0048).</summary>
public sealed record CreateRequestCommand(string Subject, string Description, Guid RequestTypeId, Guid? CategoryId, Guid? LocationId, Guid? ServiceOptionId = null);

internal sealed class CreateIncidentValidator : AbstractValidator<CreateIncidentCommand>
{
    public CreateIncidentValidator()
    {
        RuleFor(c => c.Subject).NotEmpty().MaximumLength(Ticket.SubjectMaxLength);
        RuleFor(c => c.Description).NotEmpty().MaximumLength(Ticket.DescriptionMaxLength);
    }
}

internal sealed class CreateRequestValidator : AbstractValidator<CreateRequestCommand>
{
    public CreateRequestValidator()
    {
        RuleFor(c => c.Subject).NotEmpty().MaximumLength(Ticket.SubjectMaxLength);
        RuleFor(c => c.Description).NotEmpty().MaximumLength(Ticket.DescriptionMaxLength);
        RuleFor(c => c.RequestTypeId).NotEmpty();
    }
}

/// <summary>Shared creation steps: references, intake team, number, events, audit — one transaction.</summary>
public sealed class TicketFactory(
    IAppDbContext db, ITicketNumberGenerator numbers, ICurrentActor actor, IAuditLog audit, INotificationOutbox outbox, TicketScope scope, SlaTracker sla, TicketSlaReader slaReader, ICompanyClock companyClock, TimeProvider clock)
{
    private const string InactiveReferenceMessage = "A selected category, location or request type is inactive or does not apply.";

    /// <param name="requesterId">Requester when IT creates on someone's behalf (related request); default: the actor.</param>
    /// <param name="afterCreated">Records that follow the "created" timeline event in the same save (actor id, ticket, time).</param>
    /// <param name="serviceId">Requested service: its owner team takes the ticket when it can (ADR-0049); kept on the ticket while active.</param>
    public async Task<TicketDetail> CreateAsync(
        TicketKind kind, Guid? categoryId, Guid? locationId, Func<string, Guid, Guid, DateTimeOffset, Task<Ticket>> build, CancellationToken cancellationToken,
        Guid? requesterId = null, Action<Guid, Ticket, DateTimeOffset>? afterCreated = null, Guid? serviceId = null)
    {
        var actorId = actor.UserId ?? throw new AuthenticationFailedException();
        var requester = requesterId ?? actorId;
        await EnsureReferencesAsync(kind, categoryId, locationId, cancellationToken);
        var (facts, routing) = serviceId is { } requested ? await RouteAsync(requested, cancellationToken) : (null, null);
        var teamId = routing?.TeamId
            ?? await db.Teams.Where(t => t.IsDefaultIntake && t.IsActive).Select(t => (Guid?)t.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.TicketNoIntakeTeam, "No default intake team is set.");

        Ticket? ticket = null;
        await db.RunInTransactionAsync(async ct =>
        {
            var now = clock.GetUtcNow();
            var number = TicketNumber.Format(kind, companyClock.YearOf(now), await numbers.NextAsync(kind, companyClock.YearOf(now), ct));
            ticket = await build(number, requester, teamId, now);
            if (facts is { ServiceActive: true })
            {
                ticket.SetService(serviceId, now);
            }

            db.Tickets.Add(ticket);
            await sla.OnCreatedAsync(ticket, ct);
            TicketTimeline.Record(db, ticket, TicketEventKind.Created, Visibility.Public, actorId, now);
            if (routing is not null)
            {
                // Internal: employees never see the owner team or why it was skipped (ADR-0036).
                TicketTimeline.Record(db, ticket, TicketEventKind.Routed, Visibility.Internal, actorId, now,
                    new { RoutedBy = routing.Source, Reason = routing.FallbackReason, TeamId = teamId });
            }
            audit.Record(AuditActions.TicketCreated, AuditEntityTypes.Ticket, ticket.Id, newValues: new { ticket.Number, ticket.Kind, ticket.Status });
            afterCreated?.Invoke(actorId, ticket, now);
            outbox.Add(NotificationEventTypes.TicketCreated, ticket.Id, userId: null);
            await db.SaveChangesAsync(ct);
        }, cancellationToken);

        return await TicketQueries.LoadDetailAsync(db, slaReader, clock, ticket!.Id, await scope.ViewerAsync(cancellationToken), cancellationToken);
    }

    private async Task<(ServiceRoutingFacts? Facts, RoutingDecision Routing)> RouteAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        var facts = await db.Services.Where(s => s.Id == serviceId)
            .Select(s => new ServiceRoutingFacts(
                s.IsActive,
                s.OwnerTeamId,
                db.Teams.Any(t => t.Id == s.OwnerTeamId && t.IsActive),
                db.TeamMemberships.Any(m => m.TeamId == s.OwnerTeamId && db.Users.Any(u => u.Id == m.UserId && u.IsActive))))
            .SingleOrDefaultAsync(cancellationToken);
        return (facts, TicketRouting.Decide(facts));
    }

    private async Task EnsureReferencesAsync(TicketKind kind, Guid? categoryId, Guid? locationId, CancellationToken cancellationToken)
    {
        if (categoryId is { } category)
        {
            var found = await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == category && c.IsActive, cancellationToken);
            if (found is null || !found.AppliesTo(kind))
            {
                throw new DomainException(ErrorCodes.ReferenceInactive, InactiveReferenceMessage);
            }
        }

        if (locationId is { } location && !await db.Locations.AnyAsync(l => l.Id == location && l.IsActive, cancellationToken))
        {
            throw new DomainException(ErrorCodes.ReferenceInactive, InactiveReferenceMessage);
        }
    }
}

public sealed class CreateIncidentHandler(IAppDbContext db, IValidator<CreateIncidentCommand> validator, TicketFactory factory, IAuditLog audit)
{
    private const string NotReportableMessage = "The device does not exist or is lost or retired.";

    public async Task<TicketDetail> HandleAsync(CreateIncidentCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        return await factory.CreateAsync(TicketKind.Incident, command.CategoryId, command.LocationId, async (number, requester, team, now) =>
        {
            var ticket = Ticket.CreateIncident(number, command.Subject, command.Description, command.CategoryId, command.LocationId, requester, team, now);
            if (command.AssetId is { } assetId)
            {
                // Checked inside the creating transaction: the link is saved with the ticket or not at all.
                var status = await db.Assets.Where(a => a.Id == assetId).Select(a => (AssetStatus?)a.Status).SingleOrDefaultAsync(cancellationToken);
                if (status is not { } current || !Asset.CanBeReported(current))
                {
                    throw new DomainException(ErrorCodes.TicketAssetNotReportable, NotReportableMessage);
                }

                db.TicketAssets.Add(TicketAsset.Create(ticket.Id, assetId, now));
            }

            return ticket;
        }, cancellationToken, afterCreated: (actorId, ticket, now) =>
        {
            // Same records as linking the device later (LinkTicketAssetHandler), so unlinking reads naturally.
            if (command.AssetId is { } assetId)
            {
                TicketTimeline.Record(db, ticket, TicketEventKind.AssetLinked, Visibility.Public, actorId, now, new { AssetId = assetId });
                audit.Record(AuditActions.TicketAssetLinked, AuditEntityTypes.Ticket, ticket.Id, newValues: new { AssetId = assetId });
            }
        });
    }
}

/// <summary>A request whose type requires approval also gets a pending approval for the requester's department approver (spec §3.4).</summary>
public sealed class CreateRequestHandler(IAppDbContext db, IValidator<CreateRequestCommand> validator, TicketFactory factory, INotificationOutbox outbox)
{
    public async Task<TicketDetail> HandleAsync(CreateRequestCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var type = await db.RequestTypes.AsNoTracking().SingleOrDefaultAsync(r => r.Id == command.RequestTypeId && r.IsActive, cancellationToken)
            ?? throw new DomainException(ErrorCodes.ReferenceInactive, "The request type is inactive or missing.");
        var serviceId = await ServiceFromOptionAsync(command, cancellationToken);

        return await factory.CreateAsync(TicketKind.Request, command.CategoryId, command.LocationId, async (number, requester, team, now) =>
        {
            var ticket = Ticket.CreateRequest(number, command.Subject, command.Description, command.CategoryId, command.LocationId, requester, team, type.Id, type.RequiresApproval, now);
            if (type.RequiresApproval)
            {
                var approver = await ApprovalRules.ApproverForAsync(db, requester, cancellationToken);
                db.Approvals.Add(Approval.Request(ticket.Id, approver, now));
                TicketTimeline.Record(db, ticket, TicketEventKind.ApprovalRequested, Visibility.Public, requester, now);
                outbox.Add(NotificationEventTypes.ApprovalRequested, ticket.Id, approver);
            }

            return ticket;
        }, cancellationToken, serviceId: serviceId);
    }

    /// <summary>The option's service, active or not (routing decides); an option of another request type is refused.</summary>
    private async Task<Guid?> ServiceFromOptionAsync(CreateRequestCommand command, CancellationToken cancellationToken)
    {
        if (command.ServiceOptionId is not { } optionId)
        {
            return null;
        }

        var option = await db.ServiceOptions.AsNoTracking().SingleOrDefaultAsync(o => o.Id == optionId && o.IsActive, cancellationToken)
            ?? throw new DomainException(ErrorCodes.ServiceOptionInactive, "The service option is inactive or missing.");
        if (option.RequestTypeId != command.RequestTypeId)
        {
            throw new DomainException(ErrorCodes.ServiceOptionTypeMismatch, "The service option belongs to another request type.");
        }

        return option.ServiceId;
    }
}
