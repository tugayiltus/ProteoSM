using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Audit;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary>Tests the stored settings of a provider. Settings changed during the test make the save a version conflict.</summary>
public sealed class TestAuthProviderHandler(IAppDbContext db, AuthProviderStore store, AuthProviderTester tester, IAuditLog audit, TimeProvider clock)
{
    public async Task<AuthProviderTestResult> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var provider = await store.LoadAsync(id, version: null, cancellationToken);
        AuthProviderStore.EnsureNotBuiltIn(provider);
        var result = await tester.TestAsync(provider, cancellationToken);
        provider.RecordTest(result.Ok, result.ErrorCode, clock.GetUtcNow());
        audit.Record(AuditActions.AuthProviderTested, AuditEntityTypes.AuthProvider, provider.Id, newValues: new { result.Ok, result.ErrorCode, result.SecretConfirmed });
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }
}
