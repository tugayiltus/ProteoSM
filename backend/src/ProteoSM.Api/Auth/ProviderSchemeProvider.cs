using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Auth.Directory;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Api.Auth;

/// <summary>
/// Adds one authentication scheme per enabled OpenID Connect provider in the database (ADR-0063), so a provider works or
/// stops without a restart. ASP.NET Core asks for the request handler schemes on every request and builds each one, so a
/// provider is returned only for its own callback path: a broken provider cannot disturb any other address.
/// </summary>
internal sealed class ProviderSchemeProvider(
    IOptions<AuthenticationOptions> options,
    IHttpContextAccessor http,
    IServiceScopeFactory scopes,
    IOptionsMonitorCache<OpenIdConnectOptions> cache,
    OidcOptionsVersions versions) : AuthenticationSchemeProvider(options)
{
    public override async Task<AuthenticationScheme?> GetSchemeAsync(string name) =>
        OidcSchemes.TryParseName(name, out var providerId)
            ? await FindAsync(providers => providers.Where(p => p.Id == providerId))
            : await base.GetSchemeAsync(name);

    public override async Task<IEnumerable<AuthenticationScheme>> GetRequestHandlerSchemesAsync()
    {
        var schemes = await base.GetRequestHandlerSchemesAsync();
        if (!OidcSchemes.IsCallbackPath(http.HttpContext?.Request.Path.Value, out var providerId))
        {
            return schemes;
        }

        // A provider answers on exactly one path: its own, or the old one it was registered with.
        var scheme = await FindAsync(providers => providerId is { } id
            ? providers.Where(p => p.Id == id && !p.Oidc!.UsesLegacyCallback)
            : providers.Where(p => p.Oidc!.UsesLegacyCallback));
        return scheme is null ? schemes : schemes.Append(scheme);
    }

    private async Task<AuthenticationScheme?> FindAsync(Func<IQueryable<AuthProvider>, IQueryable<AuthProvider>> filter)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var provider = await filter(db.AuthProviders.AsNoTracking().Where(p => p.IsEnabled && p.Oidc != null))
            .Select(p => new { p.Id, p.DisplayName, p.ConfigVersion })
            .SingleOrDefaultAsync(http.HttpContext?.RequestAborted ?? CancellationToken.None);
        if (provider is null)
        {
            return null;
        }

        var name = OidcSchemes.NameFor(provider.Id);
        if (versions.IsStale(provider.Id, provider.ConfigVersion))
        {
            cache.TryRemove(name);
        }

        return new AuthenticationScheme(name, provider.DisplayName, typeof(OpenIdConnectHandler));
    }
}

/// <summary>
/// The settings version each provider's cached options were built from. Comparing it with the database replaces an
/// explicit cache reset, so a change is also seen when another process saved it.
/// </summary>
internal sealed class OidcOptionsVersions
{
    private readonly ConcurrentDictionary<Guid, int> _built = new();

    public void Record(Guid providerId, int version) => _built[providerId] = version;

    /// <summary>Also true when nothing was built: a failed build stays in the options cache and must not outlive its cause.</summary>
    public bool IsStale(Guid providerId, int version) => !_built.TryGetValue(providerId, out var built) || built != version;
}
