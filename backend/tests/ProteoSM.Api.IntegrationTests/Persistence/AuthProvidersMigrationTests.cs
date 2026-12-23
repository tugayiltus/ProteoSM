using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Auth;
using ProteoSM.Infrastructure.Persistence;

namespace ProteoSM.Api.IntegrationTests.Persistence;

/// <summary>An installation with the single login method of ADR-0030 keeps its settings, secrets and linked users (ADR-0063).</summary>
public sealed class AuthProvidersMigrationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private const string BeforeProviders = "StatusCheckConstraints";
    private const string Tenant = "6F1C2B5E-0000-4000-8000-000000000001";
    private const string EntraObjectId = "aaaaaaaa-0000-4000-8000-000000000001";
    private static readonly Guid UserId = new("0193e000-0000-7000-8000-0000000000a1");
    private static readonly Guid DirectoryGuid = new("bbbbbbbb-0000-4000-8000-000000000002");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Active_ldap_is_enabled_and_a_configured_entra_waits_for_a_new_test()
    {
        await using var db = await MigrateFromAsync(
            $"""
            UPDATE auth_settings SET method = 'ldap',
              entra_tenant_id = '{Tenant}', entra_client_id = 'client', entra_client_secret_protected = 'cipher-entra', entra_allowed_domains = ARRAY['firma.com', 'firma.com', 'sirket.com'],
              ldap_host = 'dc1.sirket.local', ldap_port = 3269, ldap_security = 'start_tls', ldap_base_dn = 'DC=sirket', ldap_bind_dn = 'CN=svc', ldap_bind_password_protected = 'cipher-ldap', ldap_user_filter = '(objectClass=user)';
            """);

        var providers = await LoadAsync(db);
        Assert.Equal(3, providers.Count);
        Assert.False(providers.Single(p => p.Id == AuthProvider.LocalId).IsEnabled);

        var ldap = providers.Single(p => p.Type == AuthProviderType.Ldap);
        Assert.True(ldap.IsEnabled);
        Assert.True(ldap.IsTested);
        Assert.Equal("cipher-ldap", ldap.Ldap!.BindPasswordProtected);
        Assert.Equal(LdapSecurity.StartTls, ldap.Ldap.Security);
        Assert.Equal("(objectClass=user)", ldap.Ldap.UserFilter);
        Assert.Equal("objectGUID", ldap.Ldap.UniqueIdAttribute);
        var server = Assert.Single(ldap.Ldap.Servers);
        Assert.Equal(("dc1.sirket.local", 3269, 0), (server.Host, server.Port, server.Position));

        var entra = providers.Single(p => p.Type == AuthProviderType.Entra);
        Assert.False(entra.IsEnabled);
        Assert.False(entra.IsTested);
        Assert.Equal("cipher-entra", entra.Oidc!.ClientSecretProtected);
        Assert.Equal(Tenant, entra.Oidc.TenantId);
        Assert.True(entra.Oidc.UsesLegacyCallback);
        Assert.Equal(OidcProviderSettings.DefaultScopes, entra.Oidc.Scopes);
        Assert.Equal([("firma.com", true), ("sirket.com", true)], entra.Domains.Select(d => (d.Domain, d.IsDefault)).Order());
    }

    [Fact]
    public async Task Active_entra_keeps_its_linked_user()
    {
        await using var db = await MigrateFromAsync(
            $"""
            UPDATE auth_settings SET method = 'entra', entra_tenant_id = '{Tenant}', entra_client_id = 'client', entra_client_secret_protected = 'cipher', entra_allowed_domains = ARRAY['firma.com'];
            {InsertUser($"'{EntraObjectId}'", "NULL")}
            """);

        var entra = Assert.Single(await LoadAsync(db), p => p.Type == AuthProviderType.Entra);
        Assert.True(entra.IsEnabled);
        Assert.True(entra.IsTested);
        var identity = await db.ExternalIdentities.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((UserId, entra.Id, AuthorityKeys.Entra(Tenant), EntraObjectId), (identity.UserId, identity.ProviderId, identity.AuthorityKey, identity.SubjectId));
        Assert.Equal(EntraObjectId, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == UserId, Ct)).EntraObjectId);
    }

    [Fact]
    public async Task Without_directory_settings_only_the_local_provider_exists()
    {
        await using var db = await MigrateFromAsync("SELECT 1;");
        var local = Assert.Single(await LoadAsync(db));
        Assert.Equal(AuthProvider.LocalId, local.Id);
        Assert.True(local.IsEnabled);
        Assert.True(local.IsTested);
    }

    [Fact]
    public async Task A_linked_user_without_settings_still_gets_a_provider()
    {
        await using var db = await MigrateFromAsync(InsertUser("NULL", $"'{DirectoryGuid}'"));
        var ldap = Assert.Single(await LoadAsync(db), p => p.Type == AuthProviderType.Ldap);
        Assert.False(ldap.IsEnabled);
        Assert.False(ldap.IsTested);
        var identity = await db.ExternalIdentities.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((AuthorityKeys.Ldap(ldap.Id), DirectoryGuid.ToString()), (identity.AuthorityKey, identity.SubjectId));
    }

    private static string InsertUser(string entraObjectId, string ldapGuid) =>
        $"""
        INSERT INTO users (id, version, first_name, last_name, email, normalized_email, search_name, role, password_hash, security_stamp, is_active, must_change_password, access_failed_count, created_at, updated_at, entra_object_id, ldap_object_guid)
        VALUES ('{UserId}', 1, 'Ali', 'Kaya', 'ali@firma.com', 'ALI@FIRMA.COM', 'ali kaya', 'employee', '', 'stamp', true, false, 0, now(), now(), {entraObjectId}, {ldapGuid});
        """;

    private static Task<List<AuthProvider>> LoadAsync(AppDbContext db) =>
        db.AuthProviders.AsNoTracking().Include(p => p.Domains).Include(p => p.Oidc).Include(p => p.Ldap!.Servers).ToListAsync(Ct);

    /// <summary>Goes back to the schema before the providers, puts the old rows in and updates again.</summary>
    private async Task<AppDbContext> MigrateFromAsync(string oldRowsSql)
    {
        await database.ResetAsync();
        var db = database.CreateDbContext();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeProviders, Ct);
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            await db.Database.OpenConnectionAsync(Ct);
            command.CommandText = oldRowsSql;
            await command.ExecuteNonQueryAsync(Ct);
        }

        await migrator.MigrateAsync(cancellationToken: Ct);
        return db;
    }
}
