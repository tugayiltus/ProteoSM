using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Common.Paging;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Organization.Teams;

public sealed record ListTeamsQuery(string? Search, bool? IsActive, int Page, int PageSize);

public sealed class ListTeamsHandler(IAppDbContext db)
{
    public Task<PagedResult<TeamItem>> HandleAsync(ListTeamsQuery query, CancellationToken cancellationToken)
    {
        var teams = db.Teams.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var key = TurkishText.ToSearchKey(query.Search);
            teams = teams.Where(t => EF.Functions.Like(t.NormalizedName, LikePattern.Containing(key), LikePattern.EscapeText));
        }

        if (query.IsActive is { } isActive)
        {
            teams = teams.Where(t => t.IsActive == isActive);
        }

        return teams
            .OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Select(t => new TeamItem(
                t.Id,
                t.Name,
                t.IsActive,
                t.IsDefaultIntake,
                db.TeamMemberships.Count(m => m.TeamId == t.Id),
                t.Version,
                t.EscalationUserId,
                db.Users.Where(u => u.Id == t.EscalationUserId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault()))
            .ToPagedResultAsync(new PageRequest(query.Page, query.PageSize), cancellationToken);
    }
}
