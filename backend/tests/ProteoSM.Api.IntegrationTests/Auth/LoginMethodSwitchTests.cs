using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Notifications;
using ProteoSM.Domain.Auth;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;
using static ProteoSM.Api.IntegrationTests.Auth.TestProviders;

namespace ProteoSM.Api.IntegrationTests.Auth;

/// <summary>Who may use a local password when Local is off or another provider has the email domain (ADR-0063).</summary>
[Collection(ApiCollection4.Name)]
public sealed class LoginMethodSwitchTests(ApiFactory factory) : IAsyncLifetime
{
    private const string LdapLoginPath = "/api/v1/auth/login/ldap";
    private const string Password = TestUsers.DefaultPassword;
    private const string LdapPassword = "AdŞifresi-2026";
    private const string MappedDomain = "sirket.com";
    private const string LocalPath = "/api/v1/admin/auth-providers/00000000-0000-7000-8000-0000000010ca";

    private AuthProvider _directory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        factory.LdapDirectory.Reset();
        factory.LdapDirectory.Add("ahmet.yilmaz", "ahmet.yilmaz@sirket.com", LdapPassword);
        _directory = await AddLdapAsync(factory, "Active Directory", Default(MappedDomain));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<(ApiClient Client, User User)> AdminAsync() => ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "yonetici@sirket.com");

    private Task LocalOffAsync() => SetEnabledAsync(factory, AuthProvider.LocalId, enabled: false);

    private async Task<HttpStatusCode> LocalLoginAsync(string email)
    {
        using var response = await ApiClient.Create(factory).PostAsync(ApiClient.LoginPath, new { email, password = Password });
        return response.StatusCode;
    }

    private async Task<ApiClient> DirectoryLoginAsync(string identifier = "ahmet.yilmaz")
    {
        var client = ApiClient.Create(factory);
        using var login = await client.PostAsync(LdapLoginPath, new { providerId = _directory.Id, identifier, password = LdapPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        // The antiforgery token is bound to the signed-in user; fetch a new one after login.
        await client.RefreshCsrfAsync();
        return client;
    }

    private async Task<bool> HasTokenAsync(string email, PasswordTokenPurpose purpose)
    {
        await using var db = factory.Database.CreateDbContext();
        return await db.PasswordTokens.AnyAsync(t => t.Purpose == purpose && db.Users.Any(u => u.Id == t.UserId && u.NormalizedEmail == email), Ct);
    }

    [Fact]
    public async Task While_local_is_off_only_admins_sign_in_with_a_local_password()
    {
        await TestUsers.CreateAsync(factory, UserRole.Employee, "calisan@baska.com");
        await TestUsers.CreateAsync(factory, UserRole.ItStaff, "bt@baska.com");
        await TestUsers.CreateAsync(factory, UserRole.Admin, "yonetici@baska.com");
        var before = await LocalLoginAsync("calisan@baska.com");
        await LocalOffAsync();

        Assert.Equal(HttpStatusCode.OK, before);
        Assert.Equal(HttpStatusCode.Unauthorized, await LocalLoginAsync("calisan@baska.com"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LocalLoginAsync("bt@baska.com"));
        Assert.Equal(HttpStatusCode.OK, await LocalLoginAsync("yonetici@baska.com"));
    }

    [Fact]
    public async Task A_domain_of_an_enabled_provider_closes_the_local_password_except_for_admins()
    {
        await TestUsers.CreateAsync(factory, UserRole.Employee, "calisan@sirket.com");
        await TestUsers.CreateAsync(factory, UserRole.Admin, "yonetici@sirket.com");

        Assert.Equal(HttpStatusCode.Unauthorized, await LocalLoginAsync("calisan@sirket.com"));
        Assert.Equal(HttpStatusCode.OK, await LocalLoginAsync("yonetici@sirket.com"));

        await SetEnabledAsync(factory, _directory.Id, enabled: false);
        Assert.Equal(HttpStatusCode.OK, await LocalLoginAsync("calisan@sirket.com"));
    }

    [Fact]
    public async Task Directory_users_have_no_local_password_and_cannot_change_one()
    {
        var client = await DirectoryLoginAsync();

        using var me = await client.GetAsync(ApiClient.MePath);
        using var change = await client.PostAsync("/api/v1/auth/change-password", new { currentPassword = "x", newPassword = "YeniŞifre-2026" });

        Assert.False((await client.ReadJsonAsync<JsonElement>(me)).GetProperty("hasLocalPassword").GetBoolean());
        Assert.Equal(ErrorCodes.AuthNoLocalPassword, await ApiClient.ReadCodeAsync(change));
    }

    [Fact]
    public async Task A_password_that_no_longer_signs_in_is_not_offered_for_change()
    {
        await TestUsers.CreateAsync(factory, UserRole.Employee, "ahmet.yilmaz@sirket.com");
        var client = await DirectoryLoginAsync();

        using var me = await client.GetAsync(ApiClient.MePath);

        Assert.False((await client.ReadJsonAsync<JsonElement>(me)).GetProperty("hasLocalPassword").GetBoolean());
    }

    [Fact]
    public async Task A_temporary_password_never_blocks_a_directory_sign_in()
    {
        await using (var db = factory.Database.CreateDbContext())
        {
            db.Users.Add(User.Create("Ahmet", "Yılmaz", "ahmet.yilmaz@sirket.com", UserRole.Employee, null, null, "hash-of-a-link-never-used", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(Ct);
        }

        var client = await DirectoryLoginAsync();
        using var me = await client.GetAsync(ApiClient.MePath);

        Assert.False((await client.ReadJsonAsync<JsonElement>(me)).GetProperty("mustChangePassword").GetBoolean());
        await using var after = factory.Database.CreateDbContext();
        Assert.False((await after.Users.SingleAsync(u => u.NormalizedEmail == "ahmet.yilmaz@sirket.com", Ct)).HasLocalPassword);
    }

    [Fact]
    public async Task Enabling_local_sends_a_set_password_link_to_those_who_will_sign_in_locally()
    {
        var (admin, _) = await AdminAsync();
        await LocalOffAsync();
        await using (var db = factory.Database.CreateDbContext())
        {
            foreach (var email in (string[])["yerel@baska.com", "dizin@sirket.com", "pasif@baska.com"])
            {
                var user = User.CreateWithoutPassword("Ad", "Soyad", email, UserRole.Employee, null, null, DateTimeOffset.UtcNow);
                if (email.StartsWith("pasif", StringComparison.Ordinal))
                {
                    user.Deactivate(DateTimeOffset.UtcNow);
                }

                db.Users.Add(user);
            }

            await db.SaveChangesAsync(Ct);
        }

        using var impact = await admin.GetAsync(LocalPath + "/impact");
        using var get = await admin.GetAsync(LocalPath);
        var version = (await admin.ReadJsonAsync<JsonElement>(get)).GetProperty("version").GetUInt32();
        using var enabled = await admin.PostAsync(LocalPath + "/enable", new { version });

        Assert.Equal(1, (await admin.ReadJsonAsync<JsonElement>(impact)).GetProperty("setPasswordLinks").GetInt32());
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        Assert.True(await HasTokenAsync("yerel@baska.com", PasswordTokenPurpose.Reset));
        Assert.False(await HasTokenAsync("dizin@sirket.com", PasswordTokenPurpose.Reset));
        Assert.False(await HasTokenAsync("pasif@baska.com", PasswordTokenPurpose.Reset));
    }

    [Theory]
    [InlineData("calisan@sirket.com", UserRole.Employee, true, false)]
    [InlineData("calisan@baska.com", UserRole.Employee, true, true)]
    [InlineData("calisan@baska.com", UserRole.Employee, false, false)]
    [InlineData("yonetici@sirket.com", UserRole.Admin, false, true)]
    public async Task Forgot_password_mails_only_admins_and_local_users(string email, UserRole role, bool localOn, bool mailed)
    {
        await TestUsers.CreateAsync(factory, role, email);
        await SetEnabledAsync(factory, AuthProvider.LocalId, localOn);

        using var forgot = await ApiClient.Create(factory).PostAsync("/api/v1/auth/forgot-password", new { email });
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DispatchOutboxHandler>().HandleAsync(10, TimeSpan.FromMinutes(1), Ct);
        }

        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        Assert.Equal(mailed, await HasTokenAsync(email, PasswordTokenPurpose.Reset));
    }

    [Theory]
    [InlineData("ece@sirket.com", "employee", true, false)]
    [InlineData("ece@baska.com", "employee", true, true)]
    [InlineData("ece@baska.com", "itStaff", false, false)]
    [InlineData("ece@sirket.com", "admin", false, true)]
    public async Task A_new_user_gets_a_password_only_to_sign_in_locally(string email, string role, bool localOn, bool hasPassword)
    {
        var (admin, _) = await AdminAsync();
        await SetEnabledAsync(factory, AuthProvider.LocalId, localOn);

        using var created = await admin.PostAsync("/api/v1/admin/users", new { firstName = "Ece", lastName = "Nur", email, role, departmentId = (Guid?)null, locationId = (Guid?)null });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        await using var db = factory.Database.CreateDbContext();
        Assert.Equal(hasPassword, (await db.Users.SingleAsync(u => u.NormalizedEmail == email, Ct)).HasLocalPassword);
        Assert.Equal(hasPassword, await HasTokenAsync(email, PasswordTokenPurpose.Activation));
    }
}
