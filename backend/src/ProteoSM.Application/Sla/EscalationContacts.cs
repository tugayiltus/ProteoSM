using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Sla;

/// <summary>Who can be an SLA escalation contact (ADR-0051): an active admin or IT staff member.</summary>
public static class EscalationContacts
{
    /// <summary>
    /// Checks a new contact. A contact that is kept unchanged is not checked again, so a deactivated contact never
    /// blocks other edits; the dispatcher skips it instead.
    /// </summary>
    public static async Task EnsureValidAsync(IAppDbContext db, Guid? userId, Guid? currentUserId, CancellationToken cancellationToken)
    {
        if (userId is not { } id || id == currentUserId)
        {
            return;
        }

        var valid = await db.Users.AnyAsync(
            u => u.Id == id && u.IsActive && (u.Role == UserRole.Admin || u.Role == UserRole.ItStaff),
            cancellationToken);
        if (!valid)
        {
            throw new DomainException(ErrorCodes.EscalationContactInvalid, "The escalation contact must be an active admin or IT staff member.");
        }
    }

    /// <summary>The contact's display name, or null when there is none.</summary>
    public static async Task<string?> NameAsync(IAppDbContext db, Guid? userId, CancellationToken cancellationToken) =>
        userId is { } id
            ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FirstName + " " + u.LastName).SingleOrDefaultAsync(cancellationToken)
            : null;
}
