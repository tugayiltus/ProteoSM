using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Sla;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Organization;

namespace ProteoSM.Application.Features.Organization.Teams;

internal static class TeamQueries
{
    public const string NameTakenMessage = "Another team uses this name.";

    public static IRuleBuilderOptions<T, string> ValidTeamName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(Team.NameMaxLength);

    public static async Task<TeamDetail> LoadDetailAsync(IAppDbContext db, Guid teamId, CancellationToken cancellationToken)
    {
        var team = await db.Teams.AsNoTracking().SingleOrDefaultAsync(t => t.Id == teamId, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.Team);

        var members = await (
            from membership in db.TeamMemberships.AsNoTracking()
            where membership.TeamId == teamId
            join user in db.Users on membership.UserId equals user.Id
            orderby user.LastName, user.FirstName, user.Id
            select new TeamMemberItem(user.Id, user.FirstName, user.LastName, user.Email, user.Role, user.IsActive))
            .ToListAsync(cancellationToken);

        var escalationName = await EscalationContacts.NameAsync(db, team.EscalationUserId, cancellationToken);
        return new TeamDetail(team.Id, team.Name, team.IsActive, team.IsDefaultIntake, team.Version, members, team.EscalationUserId, escalationName);
    }

    public static async Task EnsureNameFreeAsync(IAppDbContext db, string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        var key = TurkishText.ToSearchKey(name);
        if (await db.Teams.AnyAsync(t => t.NormalizedName == key && t.Id != exceptId, cancellationToken))
        {
            throw new DomainException(ErrorCodes.TeamNameTaken, NameTakenMessage);
        }
    }
}
