using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.IntegrationTests.Tickets;
using ProteoSM.Domain.Tasks;
using ProteoSM.Domain.Tickets;
using ProteoSM.Infrastructure.Persistence;

namespace ProteoSM.Api.IntegrationTests.Changes;

/// <summary>Change templates (ADR-0055): admins keep them, staff copy them into a new change.</summary>
[Collection(ApiCollection3.Name)]
public sealed class ChangeTemplateTests(ApiFactory factory) : IAsyncLifetime
{
    private const string AdminPath = "/api/v1/admin/change-templates";
    private const string StaffPath = "/api/v1/changes/templates";
    private const string AdminServicesPath = "/api/v1/admin/services";
    private const string TemplateName = "Sunucu yaması";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static object Draft(string name = TemplateName, Guid? serviceId = null, string firstTask = "Yamayı uygula") => new
    {
        name,
        ownerTeamId = (Guid?)null,
        risk = "low",
        impact = "medium",
        serviceId,
        implementationPlan = "Yamayı kur",
        verificationPlan = "Servisi dene",
        backoutPlan = "Anlık görüntüye dön",
        tasks = new object[]
        {
            new { phase = "preparation", title = "Yedek al" },
            new { phase = "implementation", title = firstTask },
            new { phase = "verification", title = "Servisi doğrula" },
        },
    };

    private static async Task<JsonElement> CreateTemplateAsync(ApiClient admin, object draft)
    {
        using var response = await admin.PostAsync(AdminPath, draft);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await admin.ReadJsonAsync<JsonElement>(response);
    }

    private static async Task<HttpResponseMessage> UpdateTemplateAsync(ApiClient admin, JsonElement template, object draft, bool isActive) =>
        await admin.PutAsync($"{AdminPath}/{template.GetProperty("id").GetGuid()}", new { version = template.GetProperty("version").GetUInt32(), draft, isActive });

    private static async Task<HttpResponseMessage> CreateChangeAsync(ApiClient client, TicketWorld world, Guid templateId) =>
        await client.PostAsync("/api/v1/changes", new
        {
            draft = ChangeWorld.DraftBody(),
            ownerTeamId = world.ServiceDesk.Id,
            ownerId = world.DeskUser.Id,
            assetIds = Array.Empty<Guid>(),
            templateId,
        });

    private async Task<List<WorkTask>> TasksOfAsync(Guid changeId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.WorkTasks.AsNoTracking().Where(t => t.ChangeId == changeId).OrderBy(t => t.Number).ToListAsync(Ct);
    }

    [Fact]
    public async Task Admin_keeps_templates_and_staff_see_only_active_ones()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var active = await CreateTemplateAsync(world.Admin, Draft());
        var retired = await CreateTemplateAsync(world.Admin, Draft("Eski şablon"));
        using (var update = await UpdateTemplateAsync(world.Admin, retired, Draft("Eski şablon"), isActive: false))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        var all = await TicketWorld.ReadAsync(world.Admin, AdminPath);
        var offered = await TicketWorld.ReadAsync(world.Desk, StaffPath);

        Assert.Equal(2, all.GetArrayLength());
        Assert.Equal([TemplateName], offered.EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        Assert.Equal(3, active.GetProperty("tasks").GetArrayLength());
    }

    [Fact]
    public async Task Only_admins_edit_and_employees_never_see_templates()
    {
        var world = await TicketWorld.CreateAsync(factory);

        using var deskWrite = await world.Desk.PostAsync(AdminPath, Draft());
        using var employeeRead = await world.Employee.GetAsync(StaffPath);

        Assert.Equal(HttpStatusCode.Forbidden, deskWrite.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, employeeRead.StatusCode);
    }

    [Fact]
    public async Task A_template_name_is_unique()
    {
        var world = await TicketWorld.CreateAsync(factory);
        await CreateTemplateAsync(world.Admin, Draft());

        using var response = await world.Admin.PostAsync(AdminPath, Draft());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("change_templates.name_taken", await ApiClient.ReadCodeAsync(response));
    }

    [Fact]
    public async Task A_change_from_a_template_gets_its_tasks_and_service()
    {
        var world = await TicketWorld.CreateAsync(factory);
        using var serviceResponse = await world.Admin.PostAsync(AdminServicesPath, new { name = "Dosya sunucusu", description = (string?)null, ownerTeamId = world.ServiceDesk.Id });
        var service = await world.Admin.ReadJsonAsync<JsonElement>(serviceResponse);
        var template = await CreateTemplateAsync(world.Admin, Draft(serviceId: service.GetProperty("id").GetGuid()));

        using var response = await CreateChangeAsync(world.Desk, world, template.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var detail = await ChangeWorld.DetailAsync(world.Desk, await world.Desk.ReadJsonAsync<JsonElement>(response));

        var tasks = await TasksOfAsync(detail.GetProperty("id").GetGuid());
        Assert.Equal(3, tasks.Count);
        Assert.All(tasks, t => Assert.Equal((world.ServiceDesk.Id, (Guid?)null, Priority.P3, WorkTaskStatus.Open), (t.TeamId, t.AssigneeId, t.Priority, t.Status)));
        Assert.Equal("Dosya sunucusu", detail.GetProperty("service").GetProperty("name").GetString());
        Assert.Equal(TemplateName, detail.GetProperty("template").GetProperty("name").GetString());
        Assert.Equal(1, detail.GetProperty("template").GetProperty("revision").GetInt32());
    }

    [Fact]
    public async Task A_template_edit_reaches_only_later_changes()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var template = await CreateTemplateAsync(world.Admin, Draft());
        var templateId = template.GetProperty("id").GetGuid();
        using var first = await CreateChangeAsync(world.Desk, world, templateId);
        var before = await ChangeWorld.DetailAsync(world.Desk, await world.Desk.ReadJsonAsync<JsonElement>(first));

        using (var update = await UpdateTemplateAsync(world.Admin, template, Draft(firstTask: "Yeni adım"), isActive: true))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        var after = await ChangeWorld.DetailAsync(world.Desk, before);
        Assert.Equal(1, after.GetProperty("template").GetProperty("revision").GetInt32());
        Assert.DoesNotContain(await TasksOfAsync(before.GetProperty("id").GetGuid()), t => t.Title == "Yeni adım");
        using var second = await CreateChangeAsync(world.Desk, world, templateId);
        var later = await ChangeWorld.DetailAsync(world.Desk, await world.Desk.ReadJsonAsync<JsonElement>(second));
        Assert.Equal(2, later.GetProperty("template").GetProperty("revision").GetInt32());
        Assert.Contains(await TasksOfAsync(later.GetProperty("id").GetGuid()), t => t.Title == "Yeni adım");
    }

    [Fact]
    public async Task An_inactive_template_is_refused()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var template = await CreateTemplateAsync(world.Admin, Draft());
        using (var update = await UpdateTemplateAsync(world.Admin, template, Draft(), isActive: false))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        using var response = await CreateChangeAsync(world.Desk, world, template.GetProperty("id").GetGuid());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("change_templates.inactive", await ApiClient.ReadCodeAsync(response));
    }
}
