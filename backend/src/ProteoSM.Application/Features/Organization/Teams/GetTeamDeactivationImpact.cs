using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Catalog;
using ProteoSM.Application.Features.Services;
using ProteoSM.Domain.Audit;

namespace ProteoSM.Application.Features.Organization.Teams;

/// <summary>Open tickets and members of a team. Deactivating the team leaves both in place.</summary>
public sealed class GetTeamDeactivationImpactHandler(IAppDbContext db)
{
    public async Task<DeactivationImpact> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(t => t.Id == id, cancellationToken))
        {
            throw new NotFoundException(AuditEntityTypes.Team);
        }

        return new DeactivationImpact(
        [
            new(DeactivationCounts.OpenTickets, await db.Tickets.AsNoTracking().CountAsync(t => t.TeamId == id && !ImpactStatuses.ClosedTickets.Contains(t.Status), cancellationToken)),
            new(DeactivationCounts.Members, await db.TeamMemberships.AsNoTracking().CountAsync(m => m.TeamId == id, cancellationToken)),
        ]);
    }
}
