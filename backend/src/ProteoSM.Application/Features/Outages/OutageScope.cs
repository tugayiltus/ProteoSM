using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Outages;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Outages;

/// <summary>The signed-in user as outage access sees them (ADR-0054).</summary>
public sealed record OutageViewer(Guid UserId, UserRole Role, IReadOnlyList<Guid> TeamIds)
{
    public bool IsStaff => Role != UserRole.Employee;

    /// <summary>Coordinator, admin, or an IT staff member of the service's owner team.</summary>
    public bool CanWrite(Outage outage, Guid serviceOwnerTeamId) =>
        Role == UserRole.Admin
        || (Role == UserRole.ItStaff && (outage.CoordinatorId == UserId || TeamIds.Contains(serviceOwnerTeamId)));

    public TicketViewer AsTicketViewer() => new(UserId, Role, TeamIds);
}

/// <summary>
/// Outage access: every IT staff member and admin reads every outage; employees get "not found" on every outage route.
/// Writes need the coordinator, an admin or the service's owner team; others get "forbidden" (ADR-0054).
/// </summary>
public sealed class OutageScope(IAppDbContext db, ICurrentActor actor)
{
    public async Task<OutageViewer> StaffViewerAsync(CancellationToken cancellationToken)
    {
        var userId = actor.UserId ?? throw new AuthenticationFailedException();
        var role = await db.Users.Where(u => u.Id == userId).Select(u => u.Role).SingleAsync(cancellationToken);
        var teams = await db.TeamMemberships.Where(m => m.UserId == userId).Select(m => m.TeamId).ToListAsync(cancellationToken);
        var viewer = new OutageViewer(userId, role, teams);
        return viewer.IsStaff ? viewer : throw new NotFoundException(AuditEntityTypes.Outage);
    }

    /// <summary>Loads a tracked outage with its service's owner team, or throws not found (also for employees).</summary>
    public async Task<(Outage Outage, Guid OwnerTeamId, OutageViewer Viewer)> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var viewer = await StaffViewerAsync(cancellationToken);
        var outage = await db.Outages.SingleOrDefaultAsync(o => o.Id == id, cancellationToken) ?? throw new NotFoundException(AuditEntityTypes.Outage);
        var ownerTeamId = await db.Services.Where(s => s.Id == outage.ServiceId).Select(s => s.OwnerTeamId).SingleAsync(cancellationToken);
        return (outage, ownerTeamId, viewer);
    }

    /// <summary>Like <see cref="LoadAsync"/>, but viewers without the write rule get forbidden.</summary>
    public async Task<(Outage Outage, OutageViewer Viewer)> LoadForWriteAsync(Guid id, CancellationToken cancellationToken)
    {
        var (outage, ownerTeamId, viewer) = await LoadAsync(id, cancellationToken);
        return viewer.CanWrite(outage, ownerTeamId) ? (outage, viewer) : throw new ForbiddenException();
    }
}
