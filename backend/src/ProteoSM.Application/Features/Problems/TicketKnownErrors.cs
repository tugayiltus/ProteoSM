using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Knowledge;
using ProteoSM.Domain.Problems;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Problems;

public sealed record GetTicketKnownErrorsQuery(string Number);

/// <summary>
/// One known error of the ticket's service. <see cref="ArticleIsPublic"/> is true only for a published article that
/// employees can read: only that article may go into a public reply (ADR-0019).
/// </summary>
public sealed record KnownErrorSuggestion(
    string Number,
    string Title,
    Level Impact,
    string? Workaround,
    Guid? ArticleId,
    string? ArticleTitle,
    bool ArticleIsPublic);

/// <summary>The newest known errors of the incident's service and how many there are in all.</summary>
public sealed record TicketKnownErrors(int Total, IReadOnlyList<KnownErrorSuggestion> Items);

/// <summary>
/// Known errors of the same service for IT staff on an incident. The match is by service only. Employees get not
/// found, so a requester never learns a problem exists (ADR-0034).
/// </summary>
public sealed class GetTicketKnownErrorsHandler(IAppDbContext db, TicketScope tickets)
{
    /// <summary>The card shows a few rows; "Tümünü göster" opens the filtered problem list.</summary>
    public const int Limit = 5;

    private static readonly TicketKnownErrors None = new(0, []);

    public async Task<TicketKnownErrors> HandleAsync(GetTicketKnownErrorsQuery query, CancellationToken cancellationToken)
    {
        var (ticket, viewer) = await tickets.LoadAsync(query.Number, cancellationToken);
        if (!viewer.SeesInternal)
        {
            throw new NotFoundException(AuditEntityTypes.Ticket);
        }

        if (ticket.Kind != TicketKind.Incident || ticket.ServiceId is not { } serviceId)
        {
            return None;
        }

        var matches = db.Problems.AsNoTracking().Where(p => p.ServiceId == serviceId && p.Status == ProblemStatus.KnownError);
        var total = await matches.CountAsync(cancellationToken);
        if (total == 0)
        {
            return None;
        }

        var items = await (
            from p in matches
            join a in db.KnowledgeArticles on p.ArticleId equals a.Id into articles
            from a in articles.DefaultIfEmpty()
            orderby p.KnownErrorAt descending, p.Number descending
            select new KnownErrorSuggestion(
                p.Number,
                p.Title,
                p.Impact,
                p.Workaround,
                p.ArticleId,
                a == null ? null : a.Title,
                a != null && a.Status == ArticleStatus.Published && a.Visibility == ArticleVisibility.Employees)).Take(Limit).ToListAsync(cancellationToken);
        return new TicketKnownErrors(total, items);
    }
}
