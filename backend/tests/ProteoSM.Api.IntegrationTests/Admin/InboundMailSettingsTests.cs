using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.IntegrationTests.Admin;

/// <summary>Settings of the shared mailbox (ADR-0056): TLS only, a passing test before use, the password never leaves.</summary>
[Collection(ApiCollection3.Name)]
public sealed class InboundMailSettingsTests(ApiFactory factory) : IAsyncLifetime
{
    private const string SettingsPath = "/api/v1/admin/inbound-mail-settings";
    private const string TestPath = SettingsPath + "/test";
    private const string EnablePath = SettingsPath + "/enable";
    private const string DisablePath = SettingsPath + "/disable";
    private const string Host = "imap.sirket.local";
    private const string MailUser = "destek@sirket.com";
    private const string Password = "gizli-şifre-123";
    private const int ImapsPort = 993;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        factory.InboundMailbox.Reset();
    }

    public ValueTask DisposeAsync()
    {
        factory.InboundMailbox.Reset();
        return ValueTask.CompletedTask;
    }

    private Task<(ApiClient Client, User User)> AdminAsync() => ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "yonetici@example.com");

    private static async Task<JsonElement> GetAsync(ApiClient client)
    {
        using var get = await client.GetAsync(SettingsPath);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        return await client.ReadJsonAsync<JsonElement>(get);
    }

    private static async Task<uint> VersionAsync(ApiClient client) => (await GetAsync(client)).GetProperty("version").GetUInt32();

    private static async Task<HttpResponseMessage> SaveAsync(ApiClient client, string? password = Password, string host = Host, string security = "ssl_tls", string? folder = null) =>
        await client.PutAsync(SettingsPath, new { host, port = ImapsPort, security, userName = MailUser, password, folder, version = await VersionAsync(client) });

    private static async Task<string?> CodeAsync(ApiClient client, HttpResponseMessage response) =>
        (await client.ReadJsonAsync<JsonElement>(response)).TryGetProperty("code", out var code) ? code.GetString() : null;

    [Fact]
    public async Task Starts_empty_and_off_and_never_returns_the_password()
    {
        var (admin, _) = await AdminAsync();

        using (var save = await SaveAsync(admin))
        {
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);
            var body = await save.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(Password, body, StringComparison.Ordinal);
        }

        var settings = await GetAsync(admin);
        Assert.Equal((true, false, false, "INBOX"),
            (settings.GetProperty("hasPassword").GetBoolean(), settings.GetProperty("isEnabled").GetBoolean(), settings.GetProperty("isTested").GetBoolean(),
                settings.GetProperty("folder").GetString()));
        await using var db = factory.Database.CreateDbContext();
        var audit = await db.AuditEvents.Where(a => a.Action == AuditActions.InboundMailSettingsUpdated).ToListAsync(Ct);
        Assert.DoesNotContain(audit, a => (a.NewValues ?? string.Empty).Contains(Password, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Plain_text_imap_is_refused()
    {
        var (admin, _) = await AdminAsync();

        using var save = await SaveAsync(admin, security: "none");

        Assert.Equal(HttpStatusCode.BadRequest, save.StatusCode);
        Assert.Contains(ErrorCodes.InboundMailPlainText, await save.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_server_needs_the_password_again()
    {
        var (admin, _) = await AdminAsync();
        using (var first = await SaveAsync(admin))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }

        using var moved = await SaveAsync(admin, password: null, host: "imap.baska.example");

        Assert.Equal(HttpStatusCode.BadRequest, moved.StatusCode);
        Assert.Contains(ErrorCodes.InboundMailPasswordMissing, await moved.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Enable_needs_a_passing_test_of_the_current_values()
    {
        var (admin, _) = await AdminAsync();
        using (var save = await SaveAsync(admin))
        {
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        }

        using var untested = await admin.PostAsync(EnablePath, new { version = await VersionAsync(admin) });
        Assert.Equal(HttpStatusCode.Conflict, untested.StatusCode);
        Assert.Equal(ErrorCodes.InboundMailNotTested, await CodeAsync(admin, untested));

        factory.InboundMailbox.TestResult = new EmailTestResult(false, ErrorCodes.InboundMailAuthFailed, $"bad login {MailUser} {Password}");
        using (var failed = await admin.PostAsync(TestPath))
        {
            var result = await admin.ReadJsonAsync<JsonElement>(failed);
            Assert.Equal(ErrorCodes.InboundMailAuthFailed, result.GetProperty("errorCode").GetString());
            Assert.DoesNotContain(Password, result.GetProperty("detail").GetString()!, StringComparison.Ordinal);
        }

        factory.InboundMailbox.Reset();
        using (var passed = await admin.PostAsync(TestPath))
        {
            Assert.True((await admin.ReadJsonAsync<JsonElement>(passed)).GetProperty("ok").GetBoolean());
        }

        Assert.Equal(Password, Assert.Single(factory.InboundMailbox.Connections).Password);
        using var enable = await admin.PostAsync(EnablePath, new { version = await VersionAsync(admin) });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        Assert.True((await admin.ReadJsonAsync<JsonElement>(enable)).GetProperty("isEnabled").GetBoolean());

        using var disable = await admin.PostAsync(DisablePath, new { version = await VersionAsync(admin) });
        Assert.False((await admin.ReadJsonAsync<JsonElement>(disable)).GetProperty("isEnabled").GetBoolean());
    }

    [Fact]
    public async Task Changed_values_need_a_new_test()
    {
        var (admin, _) = await AdminAsync();
        using (var save = await SaveAsync(admin))
        {
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        }

        using (var test = await admin.PostAsync(TestPath))
        {
            Assert.Equal(HttpStatusCode.OK, test.StatusCode);
        }

        using (var changed = await SaveAsync(admin, folder: "Destek"))
        {
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        }

        Assert.False((await GetAsync(admin)).GetProperty("isTested").GetBoolean());
    }

    [Fact]
    public async Task Employees_cannot_reach_the_settings()
    {
        var (employee, _) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Employee, "calisan@example.com");

        using var get = await employee.GetAsync(SettingsPath);

        Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
    }
}
