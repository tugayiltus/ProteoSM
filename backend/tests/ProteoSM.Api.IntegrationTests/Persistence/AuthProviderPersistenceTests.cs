using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;

namespace ProteoSM.Api.IntegrationTests.Persistence;

public sealed class AuthProviderPersistenceTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Servers_and_domains_of_a_saved_provider_can_be_replaced()
    {
        await database.ResetAsync();
        var provider = AuthProvider.CreateLdap("Merkez", Values("dc1.local", "dc2.local"), Now);
        provider.SetDomains([new("a.com", IsDefault: true), new("b.com", IsDefault: true)], Now);
        await using (var db = database.CreateDbContext())
        {
            db.AuthProviders.Add(provider);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateDbContext())
        {
            var stored = await db.AuthProviders.Include(p => p.Domains).Include(p => p.Ldap!.Servers).SingleAsync(p => p.Id == provider.Id, Ct);
            stored.UpdateLdap(Values("dc2.local", "dc3.local", "dc1.local"), Now);
            stored.SetDomains([new("b.com", IsDefault: false), new("c.com", IsDefault: true)], Now);
            await db.SaveChangesAsync(Ct);
            stored.UpdateLdap(Values("dc3.local"), Now);
            await db.SaveChangesAsync(Ct);
        }

        await using var check = database.CreateDbContext();
        var result = await check.AuthProviders.AsNoTracking().Include(p => p.Domains).Include(p => p.Ldap!.Servers).SingleAsync(p => p.Id == provider.Id, Ct);
        Assert.Equal(["dc3.local"], result.Ldap!.Servers.Select(s => s.Host));
        Assert.Equal([("b.com", false), ("c.com", true)], result.Domains.Select(d => (d.Domain, d.IsDefault)).Order());
    }

    [Fact]
    public async Task One_domain_can_have_a_default_and_an_alternative_provider()
    {
        await database.ResetAsync();
        await SaveAsync("Merkez", "sirket.com", isDefault: true);
        await SaveAsync("Fabrika", "SIRKET.com", isDefault: false);

        await using var db = database.CreateDbContext();
        Assert.Equal([false, true], await db.AuthProviderDomains.Where(d => d.Domain == "sirket.com").Select(d => d.IsDefault).Order().ToListAsync(Ct));
    }

    [Fact]
    public async Task The_database_refuses_two_default_providers_for_one_domain()
    {
        await database.ResetAsync();
        await SaveAsync("Merkez", "sirket.com", isDefault: true);

        var error = await Assert.ThrowsAsync<DomainException>(() => SaveAsync("Fabrika", "SIRKET.com", isDefault: true));

        Assert.Equal(ErrorCodes.Duplicate, error.Code);
    }

    private async Task SaveAsync(string name, string domain, bool isDefault)
    {
        await using var db = database.CreateDbContext();
        var provider = AuthProvider.CreateLdap(name, Values("dc1.local"), Now);
        provider.SetDomains([new(domain, isDefault)], Now);
        db.AuthProviders.Add(provider);
        await db.SaveChangesAsync(Ct);
    }

    private static LdapProviderValues Values(params string[] hosts) =>
        new([.. hosts.Select(h => new LdapServerAddress(h, 636))], LdapSecurity.Ldaps, "DC=x", "CN=svc", "cipher", null, LdapAttributeMap.ActiveDirectory, 10);
}
