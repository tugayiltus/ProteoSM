using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Application.Features.Auth.Providers;

/// <summary>Loads and shows login providers for the handlers of this folder.</summary>
public sealed class AuthProviderStore(IAppDbContext db, IOptionsMonitor<AppOptions> options)
{
    public const string NameTakenMessage = "Another login provider has this name.";

    private IQueryable<AuthProvider> WithSettings => db.AuthProviders.Include(p => p.Ldap!.Servers).Include(p => p.Oidc).Include(p => p.Domains);

    /// <summary>The tracked provider; with <paramref name="version"/>, a stale one is refused.</summary>
    public async Task<AuthProvider> LoadAsync(Guid id, uint? version, CancellationToken cancellationToken)
    {
        var provider = await WithSettings.SingleOrDefaultAsync(p => p.Id == id, cancellationToken) ?? throw new NotFoundException(AuditEntityTypes.AuthProvider);
        if (version is { } expected)
        {
            db.SetExpectedVersion(provider, expected);
        }

        return provider;
    }

    public async Task<IReadOnlyList<AuthProviderDto>> ListAsync(CancellationToken cancellationToken)
    {
        var providers = await WithSettings.AsNoTracking().OrderBy(p => p.DisplayOrder).ThenBy(p => p.Id).ToListAsync(cancellationToken);
        return [.. providers.Select(ToDto)];
    }

    public AuthProviderDto ToDto(AuthProvider provider) => AuthProviderMapping.ToDto(provider, options.CurrentValue.PublicBaseUrl);

    public async Task EnsureNameFreeAsync(string displayName, Guid? except, CancellationToken cancellationToken)
    {
        var name = displayName.Trim();
        if (await db.AuthProviders.AnyAsync(p => p.DisplayName == name && p.Id != except, cancellationToken))
        {
            throw new DomainException(ErrorCodes.AuthProviderNameTaken, NameTakenMessage);
        }
    }

    public static void EnsureNotBuiltIn(AuthProvider provider)
    {
        if (provider.Type == AuthProviderType.Local)
        {
            throw new DomainException(ErrorCodes.AuthProviderBuiltIn, "The built-in provider has no settings or domains and cannot be removed.");
        }
    }
}
