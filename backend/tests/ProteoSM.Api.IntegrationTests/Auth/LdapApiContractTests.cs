using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>
/// LDAP sign-in end to end through the API against a real directory (OpenLDAP from deploy/test-directory, run by
/// tools/directory-contract-test.sh over LDAPS and StartTLS): the admin creates, tests and enables the provider, sign-in by Windows user name and
/// by email, wrong passwords, the lockout and the local admin emergency sign-in (ADR-0063). Skipped unless the
/// PROTEOSM_TEST_LDAP_* variables (see <see cref="LdapDirectoryServer"/>) are set: CI has no directory.
/// </summary>
public sealed class LdapApiContractTests(LdapContractFixture fixture) : IClassFixture<LdapContractFixture>, IAsyncLifetime
{
    private const string ProvidersPath = "/api/v1/admin/auth-providers";
    private const string LdapLoginPath = "/api/v1/auth/login/ldap";
    private const string AdminEmail = "yonetici@proteosm-test.example";
    private const string PartnerAdminEmail = "yonetici2@proteosm-test.example";
    private const string WrongPassword = "yanlis-sifre";
    private const string NoDirectory = "No test directory configured (tools/directory-contract-test.sh).";
    private const int LockThreshold = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (fixture.Factory is { } factory)
        {
            await factory.ResetAsync();
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task The_admin_test_passes_and_the_provider_can_be_enabled()
    {
        var (factory, server) = Directory();

        var providerId = await ActivateAsync(factory, server);

        await using var db = factory.Database.CreateDbContext();
        Assert.True((await db.AuthProviders.SingleAsync(p => p.Id == providerId, Ct)).IsEnabled);
    }

    [Fact]
    public async Task The_windows_user_name_and_the_email_sign_in_the_same_person()
    {
        var (factory, server) = Directory();
        var providerId = await ActivateAsync(factory, server);
        var byNameClient = ApiClient.Create(factory);

        using var byName = await LoginAsync(byNameClient, providerId, server.User, server.Password);
        using var byEmail = await LoginAsync(ApiClient.Create(factory), providerId, server.Email, server.Password);
        using var me = await byNameClient.GetAsync(ApiClient.MePath);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (byName.StatusCode, byEmail.StatusCode, me.StatusCode));
        await using var db = factory.Database.CreateDbContext();
        var normalized = User.NormalizeEmail(server.Email);
        var user = await db.Users.SingleAsync(u => u.NormalizedEmail == normalized, Ct);
        Assert.True(await db.ExternalIdentities.AnyAsync(i => i.UserId == user.Id, Ct));
    }

    [Fact]
    public async Task A_wrong_password_is_refused()
    {
        var (factory, server) = Directory();
        var providerId = await ActivateAsync(factory, server);
        var client = ApiClient.Create(factory);

        using var wrong = await LoginAsync(client, providerId, server.User, WrongPassword);
        using var me = await client.GetAsync(ApiClient.MePath);

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (wrong.StatusCode, me.StatusCode));
        Assert.Equal(ErrorCodes.InvalidCredentials, await ApiClient.ReadCodeAsync(wrong));
        Assert.Equal(ErrorCodes.Unauthenticated, await ApiClient.ReadCodeAsync(me));
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_name()
    {
        var (factory, server) = Directory();
        var providerId = await ActivateAsync(factory, server);
        var client = ApiClient.Create(factory);
        for (var i = 0; i < LockThreshold; i++)
        {
            using var wrong = await LoginAsync(client, providerId, server.User, WrongPassword);
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
            Assert.Equal(ErrorCodes.InvalidCredentials, await ApiClient.ReadCodeAsync(wrong));
        }

        using var right = await LoginAsync(client, providerId, server.User, server.Password);

        // The lock answers exactly like a wrong password (no enumeration), not with a rate limit or a directory error.
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
        Assert.Equal(ErrorCodes.InvalidCredentials, await ApiClient.ReadCodeAsync(right));
    }

    [Fact]
    public async Task The_local_admin_still_signs_in_with_a_password()
    {
        var (factory, server) = Directory();
        await ActivateAsync(factory, server);
        var client = ApiClient.Create(factory);

        await client.LoginAsync(AdminEmail);
        using var me = await client.GetAsync(ApiClient.MePath);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task The_same_user_name_and_id_in_two_directories_are_two_people()
    {
        var (factory, server) = Directory();
        var partner = LdapDirectoryServer.PartnerFromEnvironment();
        Assert.SkipWhen(partner is null, NoDirectory);
        var (own, other) = (await ActivateAsync(factory, server), await ActivateAsync(factory, partner!, PartnerAdminEmail));

        using var first = await LoginAsync(ApiClient.Create(factory), own, server.User, server.Password);
        using var second = await LoginAsync(ApiClient.Create(factory), other, partner!.User, partner.Password);
        // The password of one directory opens nothing in the other one.
        using var crossed = await LoginAsync(ApiClient.Create(factory), other, server.User, server.Password);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Unauthorized), (first.StatusCode, second.StatusCode, crossed.StatusCode));
        await using var db = factory.Database.CreateDbContext();
        var identities = await db.ExternalIdentities.ToListAsync(Ct);
        Assert.Equal(new HashSet<Guid> { own, other }, identities.Select(i => i.ProviderId).ToHashSet());
        Assert.Equal(2, identities.Select(i => i.UserId).Distinct().Count());
        var emails = new[] { User.NormalizeEmail(server.Email), User.NormalizeEmail(partner.Email) };
        Assert.Equal(2, await db.Users.CountAsync(u => emails.Contains(u.NormalizedEmail), Ct));
    }

    private (LdapContractFactory Factory, LdapDirectoryServer Server) Directory()
    {
        Assert.SkipWhen(fixture.Factory is null, NoDirectory);
        return (fixture.Factory!, fixture.Server!);
    }

    /// <summary>What an admin does: create the provider, run the test, enable it; the admin keeps a local password.</summary>
    private static async Task<Guid> ActivateAsync(LdapContractFactory factory, LdapDirectoryServer server, string adminEmail = AdminEmail)
    {
        var (admin, _) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, adminEmail);
        var map = LdapAttributeMap.ActiveDirectory;
        using var created = await admin.PostAsync(ProvidersPath + "/ldap", new
        {
            displayName = "Active Directory " + server.Host,
            servers = new[] { new { host = server.Host, port = server.Port } },
            security = server.Security,
            baseDn = server.BaseDn,
            bindDn = server.BindDn,
            bindPassword = server.BindPassword,
            userFilter = (string?)null,
            usernameAttribute = map.Username,
            emailAttribute = map.Email,
            firstNameAttribute = map.FirstName,
            lastNameAttribute = map.LastName,
            uniqueIdAttribute = map.UniqueId,
            timeoutSeconds = 10,
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await admin.ReadJsonAsync<JsonElement>(created)).GetProperty("id").GetGuid();

        using var test = await admin.PostAsync($"{ProvidersPath}/{id}/test");
        var result = await admin.ReadJsonAsync<JsonElement>(test);
        Assert.True(result.GetProperty("ok").GetBoolean(), result.ToString());

        using var tested = await admin.GetAsync($"{ProvidersPath}/{id}");
        var version = (await admin.ReadJsonAsync<JsonElement>(tested)).GetProperty("version").GetUInt32();
        using var enabled = await admin.PostAsync($"{ProvidersPath}/{id}/enable", new { version });
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        return id;
    }

    private static Task<HttpResponseMessage> LoginAsync(ApiClient client, Guid providerId, string identifier, string password) =>
        client.PostAsync(LdapLoginPath, new { providerId, identifier, password });
}
