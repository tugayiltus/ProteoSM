using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Changes;
using ProteoSM.Domain.Changes;
using ProteoSM.Domain.Notifications;
using ProteoSM.Domain.Tasks;
using ProteoSM.Domain.Users;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Notifications;

/// <summary>
/// Resolves who receives one <see cref="OutboxEvent"/>'s email, from current data (spec §3.2 step 2, §3.3), not
/// from the event's payload snapshot: a ticket's assignee or team can have changed since the event was written.
/// Inactive users never receive email. The acting user is excluded only for the two events spec §3.3 lists a
/// "not sent to" rule for (<c>ticket_assigned</c>, <c>public_reply</c>) — every other event's actor is either
/// unrelated to its recipient or, for <c>ticket_created</c>, is the requester who should get their own
/// confirmation, so excluding them everywhere would silently swallow that email.
/// </summary>
public sealed class RecipientResolver(IAppDbContext db)
{
    private static readonly IReadOnlySet<string> ActorExcludedEvents = new HashSet<string>(StringComparer.Ordinal)
    {
        NotificationEventTypes.TicketAssigned, NotificationEventTypes.PublicReply, NotificationEventTypes.TaskAssigned,
        NotificationEventTypes.ChangeBackoutStarted, NotificationEventTypes.ChangeApprovalDecided,
        NotificationEventTypes.ProblemCreated, NotificationEventTypes.ProblemAssigned,
        NotificationEventTypes.ProblemKnownError, NotificationEventTypes.ProblemResolved,
    };

    public async Task<IReadOnlyList<Recipient>> ResolveAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var ticket = outboxEvent.TicketId is { } ticketId
            ? await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticketId, cancellationToken)
            : null;

        var candidateIds = await CandidateIdsAsync(outboxEvent, ticket, cancellationToken);
        if (candidateIds.Count == 0)
        {
            return [];
        }

        var query = db.Users.AsNoTracking().Where(u => candidateIds.Contains(u.Id) && u.IsActive);
        if (ActorExcludedEvents.Contains(outboxEvent.EventType) && ActorIdOf(outboxEvent) is { } actorId)
        {
            // A plain `!= actorId` with a nullable parameter would translate to SQL's three-valued `<>`, which is
            // false (row excluded) for every row once the parameter is NULL — hence only adding this filter when
            // there is an actor to exclude, rather than always comparing against a possibly-null value.
            query = query.Where(u => u.Id != actorId);
        }

        var rows = await query
            .Select(u => new { u.Id, u.Email, u.FirstName, u.LastName })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(u => new Recipient(u.Id, u.Email, $"{u.FirstName} {u.LastName}"))];
    }

    private async Task<IReadOnlyList<Guid>> CandidateIdsAsync(OutboxEvent outboxEvent, Ticket? ticket, CancellationToken cancellationToken)
    {
        switch (outboxEvent.EventType)
        {
            case NotificationEventTypes.TicketCreated:
            case NotificationEventTypes.ApprovalDecided:
            case NotificationEventTypes.TicketCompleted:
                // user-visible resolution only: TicketCompleted is emitted for both incidents and requests
                // whenever Complete() succeeds, which is always a user-visible resolution (spec §3.3).
                return [ticket!.RequesterId];

            case NotificationEventTypes.ApprovalRequested:
                return outboxEvent.UserId is { } approver ? [approver] : [];

            case NotificationEventTypes.TicketAssigned:
                return outboxEvent.UserId is { } assignee ? [assignee] : await AssigneeOrTeamIdsAsync(ticket!, cancellationToken);

            case NotificationEventTypes.PublicReply:
                return outboxEvent.UserId == ticket!.RequesterId
                    ? await AssigneeOrTeamIdsAsync(ticket, cancellationToken)
                    : [ticket.RequesterId];

            case NotificationEventTypes.SlaWarning:
            case NotificationEventTypes.SlaBreached:
                return await AssigneeOrTeamIdsAsync(ticket!, cancellationToken);

            case NotificationEventTypes.ProblemSlaWarning:
            case NotificationEventTypes.ProblemSlaBreached:
                return await ProblemOwnerOrTeamIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.ProblemCreated:
                // The owner given at creation (the event's user) is told by problem_assigned instead.
                return (await ProblemTeamIdsAsync(outboxEvent, cancellationToken)).Where(id => id != outboxEvent.UserId).ToList();

            case NotificationEventTypes.ProblemAssigned:
                return outboxEvent.UserId is { } newOwner ? [newOwner] : await ProblemTeamIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.ProblemKnownError:
            case NotificationEventTypes.ProblemResolved:
                return await LinkedIncidentWorkerIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.TicketCauseFound:
            case NotificationEventTypes.TicketCauseResolved:
                // A closed incident needs no news about its cause.
                return IsOpen(ticket!.Status) ? [ticket.RequesterId] : [];

            case NotificationEventTypes.TaskAssigned:
                return outboxEvent.UserId is { } taskAssignee ? [taskAssignee] : await TaskTeamIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.ChangeApprovalRequested:
                return await ChangeApproverIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.ChangeApprovalDecided:
                return await ChangeAuthorAndOwnerIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.ChangeBackoutStarted:
                return await BackoutWorkerIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.LicenceExpiring:
                return await LicenceTeamIdsAsync(outboxEvent, cancellationToken);

            case NotificationEventTypes.BackupFailed:
                // Only admins can act on a backup (deploy/offsite.env, /admin/system); inactive ones are filtered above.
                return await db.Users.AsNoTracking().Where(u => u.Role == UserRole.Admin).Select(u => u.Id).ToListAsync(cancellationToken);

            case NotificationEventTypes.AccountActivation:
            case NotificationEventTypes.PasswordReset:
                return outboxEvent.UserId is { } user ? [user] : [];

            default:
                throw new ArgumentOutOfRangeException(nameof(outboxEvent), outboxEvent.EventType, "Unknown notification event type.");
        }
    }

    /// <summary>
    /// Every admin who may decide the pending approval (<see cref="ChangeApprovalFlow.Deciders"/>). After a void the admin who
    /// approved is told alone, when they may still decide; otherwise every eligible admin is.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> ChangeApproverIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var status = await db.ChangeRequests.AsNoTracking()
            .Where(c => c.Id == outboxEvent.SubjectId)
            .Select(c => c.Status)
            .SingleAsync(cancellationToken);
        // Decided, withdrawn or cancelled before dispatch: nobody has anything to decide.
        if (status != ChangeStatus.PendingApproval)
        {
            return [];
        }

        var changeId = outboxEvent.SubjectId.GetValueOrDefault();
        var eligible = ChangeApprovalFlow.Deciders(db).Where(d => d.ChangeId == changeId);
        if (ApproverIdOf(outboxEvent) is { } approverId && await eligible.AnyAsync(d => d.UserId == approverId, cancellationToken))
        {
            return [approverId];
        }

        return await eligible.Select(d => d.UserId).ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<Guid>> ChangeAuthorAndOwnerIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var change = await db.ChangeRequests.AsNoTracking()
            .Where(c => c.Id == outboxEvent.SubjectId)
            .Select(c => new { c.CreatedById, c.OwnerId })
            .SingleAsync(cancellationToken);
        return [.. new[] { change.CreatedById, change.OwnerId }.Distinct()];
    }

    /// <summary>Assignees of the change's open Geri dönüş tasks; an unassigned task goes to its team's members.</summary>
    private async Task<IReadOnlyList<Guid>> BackoutWorkerIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var tasks = await db.WorkTasks.AsNoTracking()
            .Where(t => t.ChangeId == outboxEvent.SubjectId && t.Phase == ChangePhase.Backout
                && t.Status != WorkTaskStatus.Completed && t.Status != WorkTaskStatus.Cancelled)
            .Select(t => new { t.AssigneeId, t.TeamId })
            .ToListAsync(cancellationToken);
        var ids = tasks.Where(t => t.AssigneeId is not null).Select(t => t.AssigneeId!.Value).ToHashSet();
        foreach (var teamId in tasks.Where(t => t.AssigneeId is null).Select(t => t.TeamId).Distinct())
        {
            ids.UnionWith(await TeamMemberIdsAsync(teamId, cancellationToken));
        }

        return [.. ids];
    }

    private async Task<IReadOnlyList<Guid>> AssigneeOrTeamIdsAsync(Ticket ticket, CancellationToken cancellationToken) =>
        ticket.AssigneeId is { } assignee ? [assignee] : await TeamMemberIdsAsync(ticket.TeamId, cancellationToken);

    /// <summary>The problem's owner when set and active; otherwise (no owner, or the owner was deactivated) the active members of the owner team.</summary>
    private async Task<IReadOnlyList<Guid>> ProblemOwnerOrTeamIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var problem = await db.Problems.AsNoTracking()
            .Where(p => p.Id == outboxEvent.SubjectId)
            .Select(p => new { p.OwnerId, p.OwnerTeamId })
            .SingleAsync(cancellationToken);
        if (problem.OwnerId is { } owner && await db.Users.AnyAsync(u => u.Id == owner && u.IsActive, cancellationToken))
        {
            return [owner];
        }

        return await TeamMemberIdsAsync(problem.OwnerTeamId, cancellationToken);
    }

    private async Task<IReadOnlyList<Guid>> ProblemTeamIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var teamId = await db.Problems.AsNoTracking().Where(p => p.Id == outboxEvent.SubjectId).Select(p => p.OwnerTeamId).SingleAsync(cancellationToken);
        return await TeamMemberIdsAsync(teamId, cancellationToken);
    }

    /// <summary>
    /// For each incident linked to the problem that is still open now (links and status are read at dispatch, not when the event
    /// was written): its assignee, else its team's members. Distinct, so one person gets one mail however many incidents they hold.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> LinkedIncidentWorkerIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var incidents = await (
            from link in db.ProblemTicketLinks
            where link.ProblemId == outboxEvent.SubjectId
            join t in db.Tickets on link.TicketId equals t.Id
            where t.Status != TicketStatus.Completed && t.Status != TicketStatus.Cancelled
            select new { t.AssigneeId, t.TeamId })
            .ToListAsync(cancellationToken);
        var ids = incidents.Where(i => i.AssigneeId is not null).Select(i => i.AssigneeId!.Value).ToHashSet();
        foreach (var teamId in incidents.Where(i => i.AssigneeId is null).Select(i => i.TeamId).Distinct())
        {
            ids.UnionWith(await TeamMemberIdsAsync(teamId, cancellationToken));
        }

        return [.. ids];
    }

    private static bool IsOpen(TicketStatus status) => status is not (TicketStatus.Completed or TicketStatus.Cancelled);

    /// <summary>A task event without an assignee goes to the active members of the task's current team.</summary>
    private async Task<IReadOnlyList<Guid>> TaskTeamIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var teamId = await db.WorkTasks.Where(t => t.Id == outboxEvent.SubjectId).Select(t => t.TeamId).SingleAsync(cancellationToken);
        return await TeamMemberIdsAsync(teamId, cancellationToken);
    }

    /// <summary>The active members of the team that owns the licence now.</summary>
    private async Task<IReadOnlyList<Guid>> LicenceTeamIdsAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken)
    {
        var teamId = await db.Licences.Where(l => l.Id == outboxEvent.SubjectId).Select(l => l.OwnerTeamId).SingleAsync(cancellationToken);
        return await TeamMemberIdsAsync(teamId, cancellationToken);
    }

    private Task<List<Guid>> TeamMemberIdsAsync(Guid teamId, CancellationToken cancellationToken) =>
        (from m in db.TeamMemberships
         join u in db.Users on m.UserId equals u.Id
         where m.TeamId == teamId && u.IsActive
         select m.UserId).ToListAsync(cancellationToken);

    private static Guid? ApproverIdOf(OutboxEvent outboxEvent)
    {
        using var payload = JsonDocument.Parse(outboxEvent.Payload);
        return payload.RootElement.TryGetProperty(OutboxEvent.ApproverIdKey, out var value) ? value.GetGuid() : null;
    }

    private static Guid? ActorIdOf(OutboxEvent outboxEvent)
    {
        using var payload = JsonDocument.Parse(outboxEvent.Payload);
        return payload.RootElement.TryGetProperty(OutboxEvent.ActorIdKey, out var value) ? value.GetGuid() : null;
    }
}
