using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary>
/// Shown before a provider is changed: how many active users sign in through it, and how many get a "set your password"
/// mail when it is enabled (only Local, while it is off).
/// </summary>
public sealed record AuthProviderImpactDto(int LinkedUsers, int SetPasswordLinks);

public sealed class ListAuthProvidersHandler(AuthProviderStore store)
{
    public Task<IReadOnlyList<AuthProviderDto>> HandleAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);
}

public sealed class GetAuthProviderHandler(AuthProviderStore store)
{
    public async Task<AuthProviderDto> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        store.ToDto(await store.LoadAsync(id, version: null, cancellationToken));
}

public sealed class GetAuthProviderImpactHandler(IAppDbContext db, SignInRouting routing)
{
    public async Task<AuthProviderImpactDto> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var provider = await db.AuthProviders.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.AuthProvider);
        var linked = await db.Users.CountAsync(u => u.IsActive && db.ExternalIdentities.Any(i => i.ProviderId == id && i.UserId == u.Id), cancellationToken);
        var links = provider is { Type: AuthProviderType.Local, IsEnabled: false } ? (await routing.LocalUsersWithoutPasswordAsync(cancellationToken)).Count : 0;
        return new AuthProviderImpactDto(linked, links);
    }
}
