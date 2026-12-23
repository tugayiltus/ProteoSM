using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Features.Users;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Auth.Providers;

public sealed record SetAuthProviderEnabledCommand(Guid Id, uint Version, bool IsEnabled);

/// <summary>
/// Opens a tested provider or closes one. Closing stops new sign-ins at once, open sessions go on, and an active admin
/// with a local password must remain (ADR-0063).
/// </summary>
public sealed class SetAuthProviderEnabledHandler(IAppDbContext db, AuthProviderStore store, LastAdminGuard lastAdmin, IAuditLog audit, TimeProvider clock)
{
    public async Task<AuthProviderDto> HandleAsync(SetAuthProviderEnabledCommand command, CancellationToken cancellationToken)
    {
        AuthProvider? provider = null;
        await db.RunSerializedAsync(SerializationLocks.AuthProviders, async ct =>
        {
            provider = await store.LoadAsync(command.Id, command.Version, ct);
            if (provider.IsEnabled == command.IsEnabled)
            {
                return;
            }

            if (command.IsEnabled)
            {
                provider.Enable(clock.GetUtcNow());
            }
            else
            {
                await db.LockAsync(SerializationLocks.AdminMembership, ct);
                await lastAdmin.EnsureLocalAdminAsync(ct);
                provider.Disable(clock.GetUtcNow());
            }

            audit.Record(command.IsEnabled ? AuditActions.AuthProviderEnabled : AuditActions.AuthProviderDisabled, AuditEntityTypes.AuthProvider, provider.Id, newValues: new { provider.DisplayName });
            await db.SaveChangesAsync(ct);
        }, cancellationToken);
        return store.ToDto(provider!);
    }
}
