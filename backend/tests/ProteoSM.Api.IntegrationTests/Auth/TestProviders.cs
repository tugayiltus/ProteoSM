using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Auth;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>Stores enabled login providers for a test (ADR-0063).</summary>
internal static class TestProviders
{
    public static ProviderDomainValue Default(string domain) => new(domain, IsDefault: true);

    public static ProviderDomainValue Alternative(string domain) => new(domain, IsDefault: false);

    public static Task<AuthProvider> AddEntraAsync(ApiFactory factory, string name, string tenantId, params ProviderDomainValue[] domains) =>
        AddAsync(factory, AuthProvider.CreateEntra(name, new EntraProviderValues(tenantId, "istemci-1", "cipher"), DateTimeOffset.UtcNow), domains);

    public static Task<AuthProvider> AddLdapAsync(ApiFactory factory, string name, params ProviderDomainValue[] domains) =>
        AddAsync(
            factory,
            AuthProvider.CreateLdap(
                name,
                new LdapProviderValues([new LdapServerAddress("dc1.sirket.local", 636)], LdapSecurity.Ldaps, "DC=x", "CN=svc", "cipher", null, LdapAttributeMap.ActiveDirectory, 10),
                DateTimeOffset.UtcNow),
            domains);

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
