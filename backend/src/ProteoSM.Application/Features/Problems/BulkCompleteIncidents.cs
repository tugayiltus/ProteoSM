using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Problems;
using ProteoSM.Domain.Tasks;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Problems;

public sealed record PreviewBulkCompleteQuery(string Number);

/// <summary>
/// One linked incident in the preview. <see cref="Reason"/> is a <see cref="BulkCompleteReasons"/> code when not eligible.
/// An incident the viewer cannot open shows number, subject and status only, as in the linked list (ADR-0034).
/// </summary>
public sealed record BulkCompleteCandidate(
    string Number,
    string Subject,
    string? RequesterName,
    TicketStatus Status,
    uint? Version,
    bool IsEligible,
    string? Reason,
    int? OpenTaskCount);

/// <summary>The proposed shared resolution (the problem's permanent fix) and every linked incident.</summary>
public sealed record BulkCompletePreview(string? Resolution, int MaxTickets, IReadOnlyList<BulkCompleteCandidate> Tickets);

public sealed record BulkCompleteTicket(string Number, uint Version);

public sealed record BulkCompleteIncidentsCommand(string Number, string Resolution, IReadOnlyList<BulkCompleteTicket> Tickets);

/// <summary>One row of the result: completed, or skipped with a <see cref="BulkCompleteReasons"/> code or an error code.</summary>
public sealed record BulkCompleteResultRow(string Number, bool IsCompleted, string? Reason);

public sealed record BulkCompleteResult(int CompletedCount, int SkippedCount, IReadOnlyList<BulkCompleteResultRow> Tickets);

/// <summary>Why a linked incident is not completed in a bulk run.</summary>
public static class BulkCompleteReasons
{
    public const string AlreadyClosed = "already_closed";
    public const string OnHold = "on_hold";
    public const string NoAccess = "no_access";
    public const string Changed = "changed";
    public const string NotLinked = "not_linked";
}

internal sealed class BulkCompleteIncidentsValidator : AbstractValidator<BulkCompleteIncidentsCommand>
{
    public BulkCompleteIncidentsValidator()
    {
        RuleFor(c => c.Resolution).NotEmpty().MaximumLength(Ticket.TextMaxLength);
        RuleFor(c => c.Tickets).NotEmpty().Must(t => t.Count <= BulkCompleteLimits.MaxTickets)
            .WithMessage($"At most {BulkCompleteLimits.MaxTickets} incidents per run.");
        RuleFor(c => c.Tickets).Must(t => t.Select(x => TicketNumber.Normalize(x.Number)).Distinct().Count() == t.Count)
            .WithMessage("Each incident may appear once.");
        RuleForEach(c => c.Tickets).ChildRules(t => t.RuleFor(x => x.Number).NotEmpty());
    }
}

/// <summary>Owner decision 2026-12-04: one run completes at most this many incidents.</summary>
public static class BulkCompleteLimits
{
    public const int MaxTickets = 50;
}

internal static class BulkCompleteRules
{
    private const string NameSeparator = " ";

    /// <summary>Bulk completion starts only from a resolved problem (owner decision 2026-12-04; ADR-0053).</summary>
    public static void RequireResolved(Problem problem)
    {
        if (problem.Status != ProblemStatus.Resolved)
        {
            throw new DomainException(ErrorCodes.ProblemBulkNotResolved, "Only a resolved problem completes its incidents in bulk.");
        }
    }

    public static string? ReasonFor(Ticket ticket, TicketViewer viewer) => ticket.Status switch
    {
        TicketStatus.Completed or TicketStatus.Cancelled => BulkCompleteReasons.AlreadyClosed,
        TicketStatus.OnHold => BulkCompleteReasons.OnHold,
        _ when !viewer.CanWork(ticket) => BulkCompleteReasons.NoAccess,
        _ => null,
    };

    public static async Task<IReadOnlyList<BulkCompleteCandidate>> CandidatesAsync(
        IAppDbContext db, TicketScope tickets, Guid problemId, TicketViewer viewer, CancellationToken cancellationToken)
    {
        var openable = tickets.Visible(viewer);
        var rows = await (
            from l in db.ProblemTicketLinks.AsNoTracking()
            join t in db.Tickets on l.TicketId equals t.Id
            join u in db.Users on t.RequesterId equals u.Id
            where l.ProblemId == problemId
            orderby t.Number
            select new
            {
                Ticket = t,
                CanOpen = openable.Any(o => o.Id == t.Id),
                RequesterName = u.FirstName + NameSeparator + u.LastName,
                OpenTasks = db.WorkTasks.Count(w => w.TicketId == t.Id && w.Status != WorkTaskStatus.Completed && w.Status != WorkTaskStatus.Cancelled),
            }).ToListAsync(cancellationToken);
        return [.. rows.Select(r =>
        {
            if (!r.CanOpen)
            {
                return new BulkCompleteCandidate(r.Ticket.Number, r.Ticket.Subject, null, r.Ticket.Status, null, false, BulkCompleteReasons.NoAccess, null);
            }

            var reason = ReasonFor(r.Ticket, viewer);
            return new BulkCompleteCandidate(
                r.Ticket.Number, r.Ticket.Subject, r.RequesterName, r.Ticket.Status, r.Ticket.Version, reason is null, reason, r.OpenTasks);
        })];
    }
}

/// <summary>
/// Read-only preview of a bulk completion: every incident linked to the resolved problem, eligible or not with the
/// reason, and its version for the commit. Owner team and admins only (forbidden for other staff); employees get not
/// found (ADR-0034).
/// </summary>
public sealed class PreviewBulkCompleteHandler(IAppDbContext db, ProblemScope scope, TicketScope tickets)
{
    public async Task<BulkCompletePreview> HandleAsync(PreviewBulkCompleteQuery query, CancellationToken cancellationToken)
    {
        var (problem, _) = await scope.LoadForWorkAsync(query.Number, cancellationToken);
        BulkCompleteRules.RequireResolved(problem);
        var viewer = await tickets.ViewerAsync(cancellationToken);
        var candidates = await BulkCompleteRules.CandidatesAsync(db, tickets, problem.Id, viewer, cancellationToken);
        return new BulkCompletePreview(problem.Resolution, BulkCompleteLimits.MaxTickets, candidates);
    }
}

/// <summary>
/// Completes the chosen linked incidents with one shared resolution and outcome <c>resolved</c>. Each incident goes
/// through <see cref="CompleteTicketHandler"/> with its own save, so a changed version or a lost right skips only that
/// row; the result is partial and never rolled back. The requester gets the normal <c>ticket_completed</c> mail only
/// (ADR-0053).
/// </summary>
public sealed class BulkCompleteIncidentsHandler(
    IAppDbContext db, IValidator<BulkCompleteIncidentsCommand> validator, ProblemScope scope, CompleteTicketHandler complete, IAuditLog audit)
{
    public async Task<BulkCompleteResult> HandleAsync(BulkCompleteIncidentsCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var (problem, _) = await scope.LoadForWorkAsync(command.Number, cancellationToken);
        BulkCompleteRules.RequireResolved(problem);
        var problemId = problem.Id;
        var linked = await (
            from l in db.ProblemTicketLinks.AsNoTracking()
            join t in db.Tickets on l.TicketId equals t.Id
            where l.ProblemId == problemId
            select new { t.Number, t.Status }).ToDictionaryAsync(x => x.Number, x => x.Status, cancellationToken);
        db.ClearTracked();

        var rows = new List<BulkCompleteResultRow>(command.Tickets.Count);
        foreach (var item in command.Tickets)
        {
            var number = TicketNumber.Normalize(item.Number);
            rows.Add(await CompleteOneAsync(number, item.Version, linked, command.Resolution, cancellationToken));
        }

        var completed = rows.Count(r => r.IsCompleted);
        audit.Record(AuditActions.ProblemBulkCompleted, AuditEntityTypes.Problem, problemId, newValues: new { completed, skipped = rows.Count - completed });
        await db.SaveChangesAsync(cancellationToken);
        return new BulkCompleteResult(completed, rows.Count - completed, rows);
    }

    private async Task<BulkCompleteResultRow> CompleteOneAsync(
        string number, uint version, IReadOnlyDictionary<string, TicketStatus> linked, string resolution, CancellationToken cancellationToken)
    {
        if (!linked.TryGetValue(number, out var status))
        {
            return new BulkCompleteResultRow(number, false, BulkCompleteReasons.NotLinked);
        }

        if (status is TicketStatus.Completed or TicketStatus.Cancelled)
        {
            return new BulkCompleteResultRow(number, false, BulkCompleteReasons.AlreadyClosed);
        }

        if (status == TicketStatus.OnHold)
        {
            return new BulkCompleteResultRow(number, false, BulkCompleteReasons.OnHold);
        }

        try
        {
            await complete.HandleAsync(new CompleteTicketCommand(number, version, resolution, TicketOutcome.Resolved, RootCause: null), cancellationToken);
            return new BulkCompleteResultRow(number, true, null);
        }
        catch (ConcurrencyException)
        {
            return new BulkCompleteResultRow(number, false, BulkCompleteReasons.Changed);
        }
        catch (Exception exception) when (exception is ForbiddenException or NotFoundException)
        {
            return new BulkCompleteResultRow(number, false, BulkCompleteReasons.NoAccess);
        }
        catch (DomainException exception)
        {
            return new BulkCompleteResultRow(number, false, exception.Code);
        }
        finally
        {
            // A failed save keeps its changes tracked; the next row must not save them again.
            db.ClearTracked();
        }
    }
}
