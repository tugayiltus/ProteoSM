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
        provider.SetDomains(["a.com", "b.com"], Now);
        await using (var db = database.CreateDbContext())
        {
            db.AuthProviders.Add(provider);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateDbContext())
        {
            var stored = await db.AuthProviders.Include(p => p.Domains).Include(p => p.Ldap!.Servers).SingleAsync(p => p.Id == provider.Id, Ct);
            stored.UpdateLdap(Values("dc2.local", "dc3.local", "dc1.local"), Now);
            stored.SetDomains(["b.com", "c.com"], Now);
            await db.SaveChangesAsync(Ct);
            stored.UpdateLdap(Values("dc3.local"), Now);
            await db.SaveChangesAsync(Ct);
        }

        await using var check = database.CreateDbContext();
        var result = await check.AuthProviders.AsNoTracking().Include(p => p.Domains).Include(p => p.Ldap!.Servers).SingleAsync(p => p.Id == provider.Id, Ct);
        Assert.Equal(["dc3.local"], result.Ldap!.Servers.Select(s => s.Host));
        Assert.Equal(["b.com", "c.com"], result.Domains.Select(d => d.Domain).Order());
    }

    [Fact]
    public async Task The_database_refuses_one_domain_for_two_providers()
    {
        await database.ResetAsync();
        await using var db = database.CreateDbContext();
        var first = AuthProvider.CreateLdap("Merkez", Values("dc1.local"), Now);
        first.SetDomains(["sirket.com"], Now);
        db.AuthProviders.Add(first);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        var second = AuthProvider.CreateLdap("Fabrika", Values("dc9.local"), Now);
        second.SetDomains(["SIRKET.com"], Now);
        db.AuthProviders.Add(second);
        var error = await Assert.ThrowsAsync<DomainException>(() => db.SaveChangesAsync(Ct));
        Assert.Equal(ErrorCodes.Duplicate, error.Code);
    }

    private static LdapProviderValues Values(params string[] hosts) =>
        new([.. hosts.Select(h => new LdapServerAddress(h, 636))], LdapSecurity.Ldaps, "DC=x", "CN=svc", "cipher", null, LdapAttributeMap.ActiveDirectory, 10);
}
