using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Catalog;
using ProteoSM.Application.Features.Services;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Users;

/// <summary>Work that still waits on a user. Deactivating the user leaves it in place, so the admin reassigns it.</summary>
public sealed class GetUserDeactivationImpactHandler(IAppDbContext db)
{
    public async Task<DeactivationImpact> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.Id == id, cancellationToken))
        {
            throw new NotFoundException(AuditEntityTypes.User);
        }

        return new DeactivationImpact(
        [
            new(DeactivationCounts.OpenTickets, await db.Tickets.AsNoTracking().CountAsync(t => t.AssigneeId == id && !ImpactStatuses.ClosedTickets.Contains(t.Status), cancellationToken)),
            new(DeactivationCounts.PendingApprovals, await db.Approvals.AsNoTracking().CountAsync(a => a.ApproverId == id && a.Status == ApprovalStatus.Pending, cancellationToken)),
            new(DeactivationCounts.EscalationTeams, await db.Teams.AsNoTracking().CountAsync(t => t.EscalationUserId == id && t.IsActive, cancellationToken)),
            new(DeactivationCounts.ApproverDepartments, await db.Departments.AsNoTracking().CountAsync(d => d.ApproverUserId == id && d.IsActive, cancellationToken)),
        ]);
    }
}
