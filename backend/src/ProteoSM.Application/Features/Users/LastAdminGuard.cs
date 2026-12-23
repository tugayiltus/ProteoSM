using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Users;

/// <summary>
/// The system must always keep at least one active admin (ADR-0005), and one with a local password while local sign-in
/// is off, so a broken directory never locks everybody out (ADR-0063). Callers hold <c>AdminMembership</c>.
/// </summary>
public sealed class LastAdminGuard(IAppDbContext db)
{
    public async Task EnsureAnotherActiveAdminAsync(Guid userId, CancellationToken cancellationToken)
    {
        var anotherAdminExists = await db.Users.AnyAsync(
            u => u.Id != userId && u.IsActive && u.Role == UserRole.Admin, cancellationToken);
        if (!anotherAdminExists)
        {
            throw new DomainException(ErrorCodes.LastAdmin, "The last active admin cannot be demoted or deactivated.");
        }

        if (await db.AuthProviders.AnyAsync(p => p.Id == AuthProvider.LocalId && !p.IsEnabled, cancellationToken))
        {
            await EnsureLocalAdminAsync(exceptUserId: userId, cancellationToken);
        }
    }

    /// <summary>A login provider may close only while an active admin can still sign in with a local password.</summary>
    public Task EnsureLocalAdminAsync(CancellationToken cancellationToken) => EnsureLocalAdminAsync(exceptUserId: null, cancellationToken);

    private async Task EnsureLocalAdminAsync(Guid? exceptUserId, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.Id != exceptUserId && u.IsActive && u.Role == UserRole.Admin && u.PasswordHash != string.Empty, cancellationToken))
        {
            throw new DomainException(ErrorCodes.AuthProviderNoLocalAdmin, "At least one active admin needs a local password.");
        }
    }
}
