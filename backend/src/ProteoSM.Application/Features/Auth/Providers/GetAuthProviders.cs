using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary>How many active users sign in through a provider; shown before it is disabled or removed.</summary>
public sealed record AuthProviderImpactDto(int LinkedUsers);

public sealed class ListAuthProvidersHandler(AuthProviderStore store)
{
    public Task<IReadOnlyList<AuthProviderDto>> HandleAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);
}

public sealed class GetAuthProviderHandler(AuthProviderStore store)
{
    public async Task<AuthProviderDto> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        store.ToDto(await store.LoadAsync(id, version: null, cancellationToken));
}

public sealed class GetAuthProviderImpactHandler(IAppDbContext db)
{
    public async Task<AuthProviderImpactDto> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await db.AuthProviders.AnyAsync(p => p.Id == id, cancellationToken))
        {
            throw new NotFoundException(AuditEntityTypes.AuthProvider);
        }

        return new AuthProviderImpactDto(await db.Users.CountAsync(u => u.IsActive && db.ExternalIdentities.Any(i => i.ProviderId == id && i.UserId == u.Id), cancellationToken));
    }
}
