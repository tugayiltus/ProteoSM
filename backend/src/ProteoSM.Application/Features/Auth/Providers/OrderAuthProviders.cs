using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

public sealed record OrderAuthProvidersCommand(IReadOnlyList<Guid>? Ids);

/// <summary>Sets the order on the login page. The request names every provider, so a list read before an addition is refused.</summary>
public sealed class OrderAuthProvidersHandler(IAppDbContext db, AuthProviderStore store, IAuditLog audit, TimeProvider clock)
{
    public async Task<IReadOnlyList<AuthProviderDto>> HandleAsync(OrderAuthProvidersCommand command, CancellationToken cancellationToken)
    {
        await db.RunSerializedAsync(SerializationLocks.AuthProviders, async ct =>
        {
            var providers = await db.AuthProviders.ToDictionaryAsync(p => p.Id, ct);
            if (command.Ids is not { } ids || ids.Count != providers.Count || !providers.Keys.ToHashSet().SetEquals(ids))
            {
                throw AuthProviderRules.Invalid(nameof(command.Ids), ErrorCodes.InvalidValue);
            }

            for (var position = 0; position < ids.Count; position++)
            {
                if (providers[ids[position]].DisplayOrder != position)
                {
                    providers[ids[position]].MoveTo(position, clock.GetUtcNow());
                }
            }

            audit.Record(AuditActions.AuthProvidersReordered, AuditEntityTypes.AuthProvider, entityId: null, newValues: new { Order = ids.Select(id => providers[id].DisplayName).ToList() });
            await db.SaveChangesAsync(ct);
        }, cancellationToken);
        return await store.ListAsync(cancellationToken);
    }
}
