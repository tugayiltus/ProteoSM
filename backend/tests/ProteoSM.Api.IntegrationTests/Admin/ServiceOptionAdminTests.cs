using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Catalog;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Services;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.IntegrationTests.Admin;

[Collection(ApiCollection3.Name)]
public sealed class ServiceOptionAdminTests(ApiFactory factory) : IAsyncLifetime
{
    private const string OptionsPath = "/api/v1/admin/service-options";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<ApiClient> AdminAsync() =>
        (await ApiClient.LoginAsNewUserAsync(factory, UserRole.Admin, "admin@example.com")).Client;

    private async Task<Service> ServiceAsync(string name, bool active = true)
    {
        var team = await TestData.TeamAsync(factory, $"{name} ekibi");
        var service = Service.Create(name, "İç açıklama", team.Id, DateTimeOffset.UtcNow);
        if (!active)
        {
            service.SetActive(false, DateTimeOffset.UtcNow);
        }

        await TestData.SaveAsync(factory, db => db.Services.Add(service));
        return service;
    }

    private static async Task<JsonElement> CreatedAsync(ApiClient client, object body)
    {
        using var response = await client.PostAsync(OptionsPath, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await client.ReadJsonAsync<JsonElement>(response);
    }

    private static async Task<JsonElement> ListItemAsync(ApiClient client, Guid id)
    {
        using var response = await client.GetAsync(OptionsPath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await client.ReadJsonAsync<JsonElement>(response);
        return items.EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == id);
    }

    private static Guid IdOf(JsonElement item) => item.GetProperty("id").GetGuid();

    private static uint VersionOf(JsonElement item) => item.GetProperty("version").GetUInt32();

    [Fact]
    public async Task Admin_creates_lists_and_updates_an_option()
    {
        var admin = await AdminAsync();
        var type = await TestData.RequestTypeAsync(factory, "VPN erişim talebi", requiresApproval: true);
        var vpn = await ServiceAsync("VPN");

        var created = await CreatedAsync(admin, new { title = "VPN erişimi", summary = "Uzaktan bağlantı", requestTypeId = type.Id, serviceId = vpn.Id, sortOrder = 10 });
        var listed = await ListItemAsync(admin, IdOf(created));
        using var updated = await admin.PutAsync($"{OptionsPath}/{IdOf(created)}",
            new { version = VersionOf(created), title = "VPN hesabı", summary = (string?)null, requestTypeId = type.Id, serviceId = (Guid?)null, sortOrder = 5 });

        Assert.Equal(("VPN erişim talebi", "VPN", true), (listed.GetProperty("requestTypeName").GetString(), listed.GetProperty("serviceName").GetString(), listed.GetProperty("requestTypeActive").GetBoolean()));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var after = await admin.ReadJsonAsync<JsonElement>(updated);
        Assert.Equal(("VPN hesabı", JsonValueKind.Null, 5), (after.GetProperty("title").GetString(), after.GetProperty("serviceId").ValueKind, after.GetProperty("sortOrder").GetInt32()));
    }

    [Fact]
    public async Task Titles_are_unique_ignoring_turkish_case()
    {
        var admin = await AdminAsync();
        var type = await TestData.RequestTypeAsync(factory, "İzin", requiresApproval: false);
        await CreatedAsync(admin, new { title = "İzin talebi", requestTypeId = type.Id, sortOrder = 0 });

        using var duplicate = await admin.PostAsync(OptionsPath, new { title = "izin TALEBİ", requestTypeId = type.Id, sortOrder = 0 });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(ErrorCodes.ServiceOptionTitleTaken, await ApiClient.ReadCodeAsync(duplicate));
    }

    [Fact]
    public async Task Inactive_request_type_or_service_is_refused()
    {
        var admin = await AdminAsync();
        var oldType = RequestType.Create("Eski tip", requiresApproval: false);
        oldType.Deactivate();
        await TestData.SaveAsync(factory, db => db.RequestTypes.Add(oldType));
        var type = await TestData.RequestTypeAsync(factory, "Yazılım", requiresApproval: false);
        var oldService = await ServiceAsync("Eski hizmet", active: false);

        using var byType = await admin.PostAsync(OptionsPath, new { title = "A", requestTypeId = oldType.Id, sortOrder = 0 });
        using var byService = await admin.PostAsync(OptionsPath, new { title = "B", requestTypeId = type.Id, serviceId = oldService.Id, sortOrder = 0 });

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (byType.StatusCode, byService.StatusCode));
        Assert.Equal(ErrorCodes.ReferenceInactive, await ApiClient.ReadCodeAsync(byType));
        Assert.Equal(ErrorCodes.ReferenceInactive, await ApiClient.ReadCodeAsync(byService));
    }

    [Fact]
    public async Task Option_with_deactivated_type_and_service_stays_editable()
    {
        var admin = await AdminAsync();
        var type = await TestData.RequestTypeAsync(factory, "VPN erişim talebi", requiresApproval: false);
        var vpn = await ServiceAsync("VPN");
        var created = await CreatedAsync(admin, new { title = "VPN erişimi", requestTypeId = type.Id, serviceId = vpn.Id, sortOrder = 0 });
        await using (var db = factory.Database.CreateDbContext())
        {
            (await db.RequestTypes.SingleAsync(r => r.Id == type.Id, Ct)).Deactivate();
            (await db.Services.SingleAsync(s => s.Id == vpn.Id, Ct)).SetActive(false, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        using var retitled = await admin.PutAsync($"{OptionsPath}/{IdOf(created)}",
            new { version = VersionOf(created), title = "VPN hesabı", requestTypeId = type.Id, serviceId = vpn.Id, sortOrder = 0 });

        Assert.Equal(HttpStatusCode.OK, retitled.StatusCode);
    }

    [Fact]
    public async Task Moving_an_option_to_an_inactive_service_is_refused()
    {
        var admin = await AdminAsync();
        var type = await TestData.RequestTypeAsync(factory, "Yazılım", requiresApproval: false);
        var oldService = await ServiceAsync("Eski hizmet", active: false);
        var created = await CreatedAsync(admin, new { title = "Program kurulumu", requestTypeId = type.Id, sortOrder = 0 });

        using var moved = await admin.PutAsync($"{OptionsPath}/{IdOf(created)}",
            new { version = VersionOf(created), title = "Program kurulumu", requestTypeId = type.Id, serviceId = oldService.Id, sortOrder = 0 });

        Assert.Equal(HttpStatusCode.Conflict, moved.StatusCode);
        Assert.Equal(ErrorCodes.ReferenceInactive, await ApiClient.ReadCodeAsync(moved));
    }

    [Fact]
    public async Task Deactivated_request_type_is_flagged_in_the_list()
    {
        var admin = await AdminAsync();
        var type = await TestData.RequestTypeAsync(factory, "Yazılım kurulumu", requiresApproval: false);
        var created = await CreatedAsync(admin, new { title = "Yazılım kurulumu", requestTypeId = type.Id, sortOrder = 0 });
        await using (var db = factory.Database.CreateDbContext())
        {
            (await db.RequestTypes.SingleAsync(r => r.Id == type.Id, Ct)).Deactivate();
            await db.SaveChangesAsync(Ct);
        }

        var listed = await ListItemAsync(admin, IdOf(created));

        Assert.False(listed.GetProperty("requestTypeActive").GetBoolean());
        Assert.True(listed.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task Stale_version_conflicts()
    {
        var admin = await AdminAsync();
        var type = await TestData.RequestTypeAsync(factory, "Donanım", requiresApproval: false);
        var created = await CreatedAsync(admin, new { title = "Yeni çalışan hazırlığı", requestTypeId = type.Id, sortOrder = 0 });
        var body = new { version = VersionOf(created), title = "Yeni çalışan", requestTypeId = type.Id, sortOrder = 1 };
        using var first = await admin.PutAsync($"{OptionsPath}/{IdOf(created)}", body);

        using var stale = await admin.PutAsync($"{OptionsPath}/{IdOf(created)}", body);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (first.StatusCode, stale.StatusCode));
        Assert.Equal(ErrorCodes.ConcurrencyConflict, await ApiClient.ReadCodeAsync(stale));
    }

    [Fact]
    public async Task Non_admin_gets_403()
    {
        var (itStaff, _) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.ItStaff, "it@example.com");
        var (employee, _) = await ApiClient.LoginAsNewUserAsync(factory, UserRole.Employee, "e@example.com");

        using var byIt = await itStaff.GetAsync(OptionsPath);
        using var byEmployee = await employee.GetAsync(OptionsPath);

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (byIt.StatusCode, byEmployee.StatusCode));
    }

    [Fact]
    public async Task Writes_are_audited()
    {
        var admin = await AdminAsync();
        var type = await TestData.RequestTypeAsync(factory, "Erişim", requiresApproval: false);
        var created = await CreatedAsync(admin, new { title = "Klasör erişimi", requestTypeId = type.Id, sortOrder = 0 });

        using var deactivated = await admin.PostAsync($"{OptionsPath}/{IdOf(created)}/deactivate", new { version = VersionOf(created) });

        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        await using var db = factory.Database.CreateDbContext();
        var actions = await db.AuditEvents.Where(e => e.EntityType == AuditEntityTypes.ServiceOption).Select(e => e.Action).ToListAsync(Ct);
        Assert.Equal([AuditActions.ServiceOptionCreated, AuditActions.ServiceOptionDeactivated], actions.Order().ToArray());
    }
}
