using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Services;
using ProteoSM.Domain.Knowledge;

namespace ProteoSM.Application.Features.Problems;

internal static class ProblemQueries
{
    private const string NameSeparator = " ";

    public static async Task<ProblemDetail> LoadDetailAsync(IAppDbContext db, ProblemSlaReader sla, Guid problemId, ProblemViewer viewer, CancellationToken cancellationToken)
    {
        var p = await db.Problems.AsNoTracking().SingleAsync(x => x.Id == problemId, cancellationToken);
        var team = await db.Teams.Where(x => x.Id == p.OwnerTeamId).Select(x => x.Name).SingleAsync(cancellationToken);
        var owner = p.OwnerId is { } ownerId
            ? await db.Users.Where(u => u.Id == ownerId).Select(u => u.FirstName + NameSeparator + u.LastName).SingleAsync(cancellationToken)
            : null;
        var article = p.ArticleId is { } articleId
            ? await db.KnowledgeArticles.Where(a => a.Id == articleId)
                .Select(a => new { a.Title, IsPublic = a.Status == ArticleStatus.Published && a.Visibility == ArticleVisibility.Employees })
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        return new ProblemDetail(
            p.Id, p.Number, p.Title, p.Description, p.Impact, p.Status, p.OwnerTeamId, team, p.OwnerId, owner, p.RootCause, p.Workaround,
            p.Resolution, p.CancelReason, p.ArticleId, article?.Title, p.CreatedAt, p.KnownErrorAt, p.ResolvedAt, viewer.CanWork(p), p.Version,
            await ServiceAssignment.RefAsync(db, p.ServiceId, cancellationToken),
            (await sla.LoadAsync([p.Id], cancellationToken)).GetValueOrDefault(p.Id),
            article?.IsPublic ?? false);
    }
}
