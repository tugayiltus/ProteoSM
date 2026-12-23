using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>Stores enabled login providers for a test (ADR-0063).</summary>
internal static class TestProviders
{
    public const string TenantId = "6f1c2b5e-1a2b-4c3d-8e9f-0a1b2c3d4e5f";
    public const string AllowedDomain = "sirket.com";

    public static ProviderDomainValue Default(string domain) => new(domain, IsDefault: true);

    public static ProviderDomainValue Alternative(string domain) => new(domain, IsDefault: false);

    public static Task<AuthProvider> AddEntraAsync(ApiFactory factory) => AddEntraAsync(factory, "Microsoft", TenantId, Default(AllowedDomain));

    public static Task<AuthProvider> AddEntraAsync(ApiFactory factory, string name, string tenantId, params ProviderDomainValue[] domains) =>
        AddEntraAsync(factory, name, tenantId, "istemci-1", "secret", domains);

    public static Task<AuthProvider> AddEntraAsync(ApiFactory factory, string name, string tenantId, string clientId, string secret, params ProviderDomainValue[] domains) =>
        AddAsync(factory, AuthProvider.CreateEntra(name, new EntraProviderValues(tenantId, clientId, Protect(factory, secret)), DateTimeOffset.UtcNow), domains);

    public static Task<AuthProvider> AddOidcAsync(ApiFactory factory, string name, string authority, params ProviderDomainValue[] domains) =>
        AddAsync(factory, AuthProvider.CreateOidc(name, OidcValues(factory, authority), DateTimeOffset.UtcNow), domains);

    public static OidcProviderValues OidcValues(ApiFactory factory, string authority) =>
        new(authority, null, "proteosm", Protect(factory, "secret"), OidcProviderSettings.DefaultScopes, OidcClaimMap.Standard, RequireVerifiedEmail: true);

    public static Task<AuthProvider> AddLdapAsync(ApiFactory factory, string name, params ProviderDomainValue[] domains) =>
        AddLdapAsync(factory, name, new LdapServerAddress("dc1.sirket.local", 636), LdapSecurity.Ldaps, "DC=x", "CN=svc", "svc-pass", domains);

    public static Task<AuthProvider> AddLdapAsync(
        ApiFactory factory, string name, LdapServerAddress server, LdapSecurity security, string baseDn, string bindDn, string bindPassword, params ProviderDomainValue[] domains)
    {
        var values = new LdapProviderValues([server], security, baseDn, bindDn, Protect(factory, bindPassword), null, LdapAttributeMap.ActiveDirectory, 10);
        return AddAsync(factory, AuthProvider.CreateLdap(name, values, DateTimeOffset.UtcNow), domains);
    }

    public static async Task SetEnabledAsync(ApiFactory factory, Guid providerId, bool enabled)
    {
        await using var db = factory.Database.CreateDbContext();
        var provider = await db.AuthProviders.SingleAsync(p => p.Id == providerId, TestContext.Current.CancellationToken);
        if (enabled)
        {
            provider.Enable(DateTimeOffset.UtcNow);
        }
        else
        {
            provider.Disable(DateTimeOffset.UtcNow);
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static string Protect(ApiFactory factory, string secret) => factory.Services.GetRequiredService<IAuthSecretProtector>().Protect(secret);

    private static async Task<AuthProvider> AddAsync(ApiFactory factory, AuthProvider provider, ProviderDomainValue[] domains)
    {
        var now = DateTimeOffset.UtcNow;
        provider.SetDomains(domains, now);
        provider.RecordTest(ok: true, errorCode: null, now);
        provider.Enable(now);
        await using var db = factory.Database.CreateDbContext();
        db.AuthProviders.Add(provider);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return provider;
    }
}
