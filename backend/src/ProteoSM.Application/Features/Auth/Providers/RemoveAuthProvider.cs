using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Users;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

public sealed record RemoveAuthProviderCommand(Guid Id, uint Version);

/// <summary>Removes a disabled provider with its settings, domains and identities; the users and their history stay (ADR-0063).</summary>
public sealed class RemoveAuthProviderHandler(IAppDbContext db, AuthProviderStore store, LastAdminGuard lastAdmin, IAuditLog audit)
{
    public Task HandleAsync(RemoveAuthProviderCommand command, CancellationToken cancellationToken) =>
        db.RunSerializedAsync(SerializationLocks.AuthProviders, async ct =>
        {
            var provider = await store.LoadAsync(command.Id, command.Version, ct);
            AuthProviderStore.EnsureNotBuiltIn(provider);
            if (provider.IsEnabled)
            {
                throw new DomainException(ErrorCodes.AuthProviderEnabled, "An enabled provider cannot be removed.");
            }

            await db.LockAsync(SerializationLocks.AdminMembership, ct);
            await lastAdmin.EnsureLocalAdminAsync(ct);
            var identities = await db.ExternalIdentities.CountAsync(i => i.ProviderId == provider.Id, ct);
            db.AuthProviders.Remove(provider);
            audit.Record(AuditActions.AuthProviderRemoved, AuditEntityTypes.AuthProvider, provider.Id,
                oldValues: new { provider.Type, provider.DisplayName, Domains = AuthProviderMapping.ToValues(provider), RemovedIdentities = identities });
            await db.SaveChangesAsync(ct);
        }, cancellationToken);
}
