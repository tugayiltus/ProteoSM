using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Application.Features.Auth.Directory;

/// <summary>
/// OpenID Connect sign-in after the token was validated (ADR-0063): only through an enabled provider and only for an
/// identity its mapper accepts. Refusals are audited and throw <see cref="AuthenticationFailedException"/>.
/// </summary>
public sealed class OidcSignInHandler(IAppDbContext db, DirectorySignInHandler signIn, IAuditLog audit)
{
    public async Task<SessionUser> HandleAsync(Guid providerId, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var provider = await db.AuthProviders.AsNoTracking()
            .Include(p => p.Oidc)
            .SingleOrDefaultAsync(p => p.Id == providerId && p.IsEnabled, cancellationToken);
        var identity = provider?.Oidc is { } settings ? Map(principal, provider.Type, settings) : null;
        if (identity is null)
        {
            audit.Record(AuditActions.LoginFailed, AuditEntityTypes.User, entityId: null,
                newValues: new { Provider = provider?.DisplayName, ProviderId = providerId, Tenant = principal.FindFirst(EntraIdentityMapper.TenantClaim)?.Value });
            await db.SaveChangesAsync(cancellationToken);
            throw new AuthenticationFailedException();
        }

        return await signIn.HandleAsync(identity, cancellationToken);
    }

    private static DirectoryIdentity? Map(ClaimsPrincipal principal, AuthProviderType type, OidcProviderSettings settings) =>
        type == AuthProviderType.Entra
            ? EntraIdentityMapper.Map(principal, settings.ProviderId, settings.TenantId ?? string.Empty)
            : OidcIdentityMapper.Map(principal, settings);
}
