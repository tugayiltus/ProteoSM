using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.IntegrationTests.Sla;

/// <summary>The global and per-team SLA escalation contacts (ADR-0051).</summary>
[Collection(ApiCollection3.Name)]
public sealed class EscalationContactTests(ApiFactory factory) : IAsyncLifetime
{
    private const string SettingsPath = "/api/v1/admin/system-settings";
    private const string TeamsPath = "/api/v1/admin/teams";

    private ApiClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        (_admin, _) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "yonetici@example.com");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await _admin.ReadJsonAsync<JsonElement>(response);
    }

    private async Task<JsonElement> SettingsAsync()
    {
        using var response = await _admin.GetAsync(SettingsPath);
        return await JsonAsync(response);
    }

    private Task<HttpResponseMessage> PutSettingsAsync(JsonElement current, Guid? escalationUserId) =>
        _admin.PutAsync(SettingsPath, new
        {
            licenceNoticeDays = current.GetProperty("licenceNoticeDays").GetInt32(),
            warrantyWindowDays = current.GetProperty("warrantyWindowDays").GetInt32(),
            version = current.GetProperty("version").GetUInt32(),
            escalationUserId,
        });

    private Task<HttpResponseMessage> PutTeamAsync(JsonElement team, Guid? escalationUserId, string? name = null) =>
        _admin.PutAsync($"{TeamsPath}/{team.GetProperty("id").GetGuid()}", new
        {
            version = team.GetProperty("version").GetUInt32(),
            name = name ?? team.GetProperty("name").GetString(),
            escalationUserId,
        });

    private async Task<JsonElement> CreateTeamAsync(string name)
    {
        using var response = await _admin.PostAsync(TeamsPath, new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await _admin.ReadJsonAsync<JsonElement>(response);
    }

    private async Task DeactivateAsync(Guid userId)
    {
        await using var db = factory.Database.CreateDbContext();
        var user = await db.Users.FindAsync([userId], TestContext.Current.CancellationToken);
        user!.Deactivate(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_global_contact_is_saved_shown_by_name_audited_and_cleared()
    {
        var lead = await TestUsers.CreateAsync(factory, UserRole.ItStaff, "lead@example.com");

        using var saved = await PutSettingsAsync(await SettingsAsync(), lead.Id);
        var shown = await JsonAsync(saved);
        Assert.Equal(lead.Id, shown.GetProperty("escalationUserId").GetGuid());
        Assert.False(string.IsNullOrWhiteSpace(shown.GetProperty("escalationUserName").GetString()));

        using var cleared = await PutSettingsAsync(shown, escalationUserId: null);
        Assert.Equal(JsonValueKind.Null, (await JsonAsync(cleared)).GetProperty("escalationUserId").ValueKind);

        await using var db = factory.Database.CreateDbContext();
        var audits = await db.AuditEvents.Where(e => e.Action == AuditActions.SystemSettingsUpdated).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, audits.Count);
        Assert.Contains(audits, a => a.NewValues != null && a.NewValues.Contains(lead.Id.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_employee_inactive_or_unknown_user_is_refused_as_global_contact()
    {
        var employee = await TestUsers.CreateAsync(factory, UserRole.Employee, "employee@example.com");
        var gone = await TestUsers.CreateAsync(factory, UserRole.ItStaff, "gone@example.com");
        await DeactivateAsync(gone.Id);
        var current = await SettingsAsync();

        foreach (var userId in new[] { employee.Id, gone.Id, Guid.NewGuid() })
        {
            using var response = await PutSettingsAsync(current, userId);
            Assert.Equal(ErrorCodes.EscalationContactInvalid, await ApiClient.ReadCodeAsync(response));
        }
    }

    [Fact]
    public async Task A_kept_contact_that_became_inactive_does_not_block_other_changes()
    {
        var lead = await TestUsers.CreateAsync(factory, UserRole.Admin, "lead@example.com");
        using var saved = await PutSettingsAsync(await SettingsAsync(), lead.Id);
        var current = await JsonAsync(saved);
        await DeactivateAsync(lead.Id);

        using var again = await PutSettingsAsync(current, lead.Id);

        Assert.Equal(lead.Id, (await JsonAsync(again)).GetProperty("escalationUserId").GetGuid());
    }

    [Fact]
    public async Task A_team_overrides_the_contact_under_the_same_rule()
    {
        var team = await CreateTeamAsync("Ağ Ekibi");
        Assert.Equal(JsonValueKind.Null, team.GetProperty("escalationUserId").ValueKind);
        var lead = await TestUsers.CreateAsync(factory, UserRole.ItStaff, "lead@example.com");
        var employee = await TestUsers.CreateAsync(factory, UserRole.Employee, "employee@example.com");

        using var refused = await PutTeamAsync(team, employee.Id);
        Assert.Equal(ErrorCodes.EscalationContactInvalid, await ApiClient.ReadCodeAsync(refused));

        using var saved = await PutTeamAsync(team, lead.Id);
        var withContact = await JsonAsync(saved);
        Assert.Equal(lead.Id, withContact.GetProperty("escalationUserId").GetGuid());
        Assert.False(string.IsNullOrWhiteSpace(withContact.GetProperty("escalationUserName").GetString()));
        using var list = await _admin.GetAsync(TeamsPath);
        var listed = (await JsonAsync(list)).GetProperty("items")[0];
        Assert.Equal((lead.Id, withContact.GetProperty("escalationUserName").GetString()), (listed.GetProperty("escalationUserId").GetGuid(), listed.GetProperty("escalationUserName").GetString()));

        using var cleared = await PutTeamAsync(withContact, escalationUserId: null, name: "Ağ ve Altyapı");
        var after = await JsonAsync(cleared);
        Assert.Equal((JsonValueKind.Null, "Ağ ve Altyapı"), (after.GetProperty("escalationUserId").ValueKind, after.GetProperty("name").GetString()));
    }
}
