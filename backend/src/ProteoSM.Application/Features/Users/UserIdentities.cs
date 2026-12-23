using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Users;

/// <param name="LinkAllowedUntil">Until then one more identity may be linked by email; null when it is not allowed.</param>
public sealed record UserIdentitiesDto(DateTimeOffset? LinkAllowedUntil, IReadOnlyList<UserIdentityDto> Items);

public sealed record UserIdentityDto(Guid Id, Guid ProviderId, string ProviderName, AuthProviderType ProviderType, DateTimeOffset LinkedAt, DateTimeOffset? LastSignInAt);

/// <summary>The external identities that sign in as a user (ADR-0063).</summary>
public sealed class ListUserIdentitiesHandler(IAppDbContext db, TimeProvider clock)
{
    public async Task<UserIdentitiesDto> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken) ?? throw new NotFoundException(AuditEntityTypes.User);
        var items = await db.ExternalIdentities
            .Where(i => i.UserId == userId)
            .Join(db.AuthProviders, i => i.ProviderId, p => p.Id, (i, p) => new { Identity = i, Provider = p })
            .OrderBy(x => x.Identity.LinkedAt)
            .Select(x => new UserIdentityDto(x.Identity.Id, x.Provider.Id, x.Provider.DisplayName, x.Provider.Type, x.Identity.LinkedAt, x.Identity.LastSignInAt))
            .ToListAsync(cancellationToken);
        return new UserIdentitiesDto(user.CanLinkIdentity(clock.GetUtcNow()) ? user.IdentityLinkAllowedUntil : null, items);
    }
}

public sealed record UnlinkUserIdentityCommand(Guid UserId, Guid IdentityId);

/// <summary>Removes one identity of a user; open sessions go on.</summary>
public sealed class UnlinkUserIdentityHandler(IAppDbContext db, IAuditLog audit)
{
    public Task HandleAsync(UnlinkUserIdentityCommand command, CancellationToken cancellationToken) =>
        db.RunSerializedAsync(SerializationLocks.IdentityLink, async ct =>
        {
            var identity = await db.ExternalIdentities.SingleOrDefaultAsync(i => i.Id == command.IdentityId && i.UserId == command.UserId, ct)
                ?? throw new NotFoundException(AuditEntityTypes.User);
            db.ExternalIdentities.Remove(identity);
            audit.Record(AuditActions.UserIdentityUnlinked, AuditEntityTypes.User, command.UserId, oldValues: new { identity.ProviderId });
            await db.SaveChangesAsync(ct);
        }, cancellationToken);
}

/// <summary>Allows one more identity to be linked to a user by email for a limited time.</summary>
public sealed class AllowIdentityLinkHandler(IAppDbContext db, ListUserIdentitiesHandler identities, IAuditLog audit, TimeProvider clock)
{
    public async Task<UserIdentitiesDto> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.RunSerializedAsync(SerializationLocks.IdentityLink, async ct =>
        {
            var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundException(AuditEntityTypes.User);
            user.AllowIdentityLink(clock.GetUtcNow());
            audit.Record(AuditActions.UserIdentityLinkAllowed, AuditEntityTypes.User, user.Id, newValues: new { Until = user.IdentityLinkAllowedUntil });
            await db.SaveChangesAsync(ct);
        }, cancellationToken);
        return await identities.HandleAsync(userId, cancellationToken);
    }
}
