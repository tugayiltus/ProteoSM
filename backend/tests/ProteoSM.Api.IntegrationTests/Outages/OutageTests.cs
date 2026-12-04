using System.Net;
using System.Text.Json;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.IntegrationTests.Tickets;
using ProteoSM.Domain.Common;

namespace ProteoSM.Api.IntegrationTests.Outages;

[Collection(ApiCollection3.Name)]
public sealed class OutageTests(ApiFactory factory) : IAsyncLifetime
{
    private const string OutagesPath = "/api/v1/outages";
    private const string AdminServicesPath = "/api/v1/admin/services";
    private const string ServiceName = "E-posta";
    private const string PublicText = "E-posta hizmetinde kesinti var; çalışıyoruz.";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>A ticket world plus a service owned by the service desk (Desk is a member, Field is not).</summary>
    private static async Task<(TicketWorld World, Guid ServiceId)> SetupAsync(ApiFactory factory)
    {
        var world = await TicketWorld.CreateAsync(factory);
        using var response = await world.Admin.PostAsync(AdminServicesPath, new { name = ServiceName, ownerTeamId = world.ServiceDesk.Id });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var service = await world.Admin.ReadJsonAsync<JsonElement>(response);
        return (world, service.GetProperty("id").GetGuid());
    }

    private static async Task<HttpResponseMessage> DeclareRawAsync(ApiClient client, Guid serviceId, string? ticketNumber = null, Guid? coordinatorId = null) =>
        await client.PostAsync(OutagesPath, new { serviceId, coordinatorId, publicText = PublicText, ticketNumber });

    private static async Task<JsonElement> DeclareAsync(ApiClient client, Guid serviceId, string? ticketNumber = null)
    {
        using var response = await DeclareRawAsync(client, serviceId, ticketNumber);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await client.ReadJsonAsync<JsonElement>(response);
    }

    private static string PathOf(JsonElement outage, string? action = null) =>
        action is null ? $"{OutagesPath}/{IdOf(outage)}" : $"{OutagesPath}/{IdOf(outage)}/{action}";

    private static Guid IdOf(JsonElement outage) => outage.GetProperty("id").GetGuid();

    private static uint VersionOf(JsonElement outage) => outage.GetProperty("version").GetUInt32();

    private static JsonElement[] Tickets(JsonElement outage) => [.. outage.GetProperty("tickets").EnumerateArray()];

    [Fact]
    public async Task Declaring_from_an_incident_links_it_and_the_incident_shows_the_outage()
    {
        var (world, serviceId) = await SetupAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee, "Posta gelmiyor");
        var number = TicketWorld.NumberOf(incident);

        var outage = await DeclareAsync(world.Desk, serviceId, number);

        Assert.Equal(ServiceName, outage.GetProperty("serviceName").GetString());
        Assert.Equal("active", outage.GetProperty("status").GetString());
        Assert.Equal(world.DeskUser.Id, outage.GetProperty("coordinatorId").GetGuid());
        Assert.True(outage.GetProperty("canWrite").GetBoolean());
        var linked = Assert.Single(Tickets(outage));
        Assert.Equal(number, linked.GetProperty("number").GetString());
        Assert.True(linked.GetProperty("canOpen").GetBoolean());
        var onTicket = await TicketWorld.ReadAsync(world.Desk, TicketWorld.PathOf(incident, "outage"));
        Assert.Equal(IdOf(outage), onTicket.GetProperty("id").GetGuid());
        var list = await TicketWorld.ReadAsync(world.Field, $"{OutagesPath}?status=active");
        Assert.Equal(1, Assert.Single(list.EnumerateArray()).GetProperty("ticketCount").GetInt32());
    }

    [Fact]
    public async Task A_second_active_outage_on_the_same_service_is_a_conflict()
    {
        var (world, serviceId) = await SetupAsync(factory);
        await DeclareAsync(world.Desk, serviceId);

        using var response = await DeclareRawAsync(world.Field, serviceId);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ErrorCodes.OutageAlreadyActive, await ApiClient.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Ending_leaves_linked_incidents_unchanged_and_blocks_further_writes()
    {
        var (world, serviceId) = await SetupAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var outage = await DeclareAsync(world.Desk, serviceId, TicketWorld.NumberOf(incident));
        var before = await TicketWorld.ReadAsync(world.Desk, TicketWorld.PathOf(incident));

        using var end = await world.Desk.PostAsync(PathOf(outage, "end"), new { version = VersionOf(outage) });
        Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        var ended = await world.Desk.ReadJsonAsync<JsonElement>(end);

        Assert.Equal("resolved", ended.GetProperty("status").GetString());
        var after = await TicketWorld.ReadAsync(world.Desk, TicketWorld.PathOf(incident));
        Assert.Equal(before.GetProperty("status").GetString(), after.GetProperty("status").GetString());
        using var note = await world.Desk.PostAsync(PathOf(outage, "updates"), new { text = "Hâlâ bakıyoruz" });
        Assert.Equal(HttpStatusCode.Conflict, note.StatusCode);
        Assert.Equal(ErrorCodes.OutageEnded, await ApiClient.ReadCodeAsync(note));
        var again = await DeclareAsync(world.Desk, serviceId);
        Assert.NotEqual(IdOf(outage), IdOf(again));
    }

    [Fact]
    public async Task Employees_get_not_found_on_every_outage_route()
    {
        var (world, serviceId) = await SetupAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var outage = await DeclareAsync(world.Desk, serviceId, TicketWorld.NumberOf(incident));

        using var list = await world.Employee.GetAsync(OutagesPath);
        using var detail = await world.Employee.GetAsync(PathOf(outage));
        using var onTicket = await world.Employee.GetAsync(TicketWorld.PathOf(incident, "outage"));
        using var declare = await DeclareRawAsync(world.Employee, serviceId);

        Assert.All([list, detail, onTicket, declare], r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
    }

    [Fact]
    public async Task Staff_outside_the_ticket_scope_see_the_link_without_access_and_may_not_write()
    {
        var (world, serviceId) = await SetupAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var outage = await DeclareAsync(world.Desk, serviceId, TicketWorld.NumberOf(incident));

        var seen = await TicketWorld.ReadAsync(world.Field, PathOf(outage));

        Assert.False(seen.GetProperty("canWrite").GetBoolean());
        var row = Assert.Single(Tickets(seen));
        Assert.False(row.GetProperty("canOpen").GetBoolean());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("priority").ValueKind);
        using var note = await world.Field.PostAsync(PathOf(outage, "updates"), new { text = "Saha bilgisi" });
        Assert.Equal(HttpStatusCode.Forbidden, note.StatusCode);
        using var link = await world.Field.PostAsync(PathOf(outage, "tickets"), new { ticketNumber = TicketWorld.NumberOf(incident) });
        Assert.Equal(HttpStatusCode.NotFound, link.StatusCode);
    }

    [Fact]
    public async Task Update_entries_are_kept_newest_first_and_an_incident_links_once()
    {
        var (world, serviceId) = await SetupAsync(factory);
        var incident = await TicketWorld.CreateIncidentAsync(world.Employee);
        var outage = await DeclareAsync(world.Desk, serviceId, TicketWorld.NumberOf(incident));

        using var first = await world.Desk.PostAsync(PathOf(outage, "updates"), new { text = "Sağlayıcı arandı" });
        using var second = await world.Desk.PostAsync(PathOf(outage, "updates"), new { text = "Yedek hat açıldı" });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var detail = await world.Desk.ReadJsonAsync<JsonElement>(second);

        Assert.Equal(["Yedek hat açıldı", "Sağlayıcı arandı"], detail.GetProperty("updates").EnumerateArray().Select(u => u.GetProperty("text").GetString()));
        using var twice = await world.Desk.PostAsync(PathOf(outage, "tickets"), new { ticketNumber = TicketWorld.NumberOf(incident) });
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal(ErrorCodes.OutageTicketAlreadyLinked, await ApiClient.ReadCodeAsync(twice));
        using var unlink = await world.Desk.DeleteAsync(PathOf(outage, $"tickets/{TicketWorld.NumberOf(incident)}"));
        Assert.Equal(HttpStatusCode.OK, unlink.StatusCode);
        Assert.Empty(Tickets(await world.Desk.ReadJsonAsync<JsonElement>(unlink)));
    }

    [Fact]
    public async Task An_admin_reassigns_a_deactivated_coordinator_to_active_staff_only()
    {
        var (world, serviceId) = await SetupAsync(factory);
        var outage = await DeclareAsync(world.Desk, serviceId);
        await TestData.SaveAsync(factory, db => db.Users.Single(u => u.Id == world.DeskUser.Id).Deactivate(DateTimeOffset.UtcNow));

        var seen = await TicketWorld.ReadAsync(world.Admin, PathOf(outage));
        Assert.False(seen.GetProperty("coordinatorIsActive").GetBoolean());

        using var toEmployee = await world.Admin.PutAsync(PathOf(outage), new { version = VersionOf(seen), coordinatorId = world.EmployeeUser.Id, publicText = PublicText });
        Assert.Equal(ErrorCodes.OutageCoordinatorNotStaff, await ApiClient.ReadCodeAsync(toEmployee));
        using var toField = await world.Admin.PutAsync(PathOf(outage), new { version = VersionOf(seen), coordinatorId = world.FieldUser.Id, publicText = PublicText });
        Assert.Equal(HttpStatusCode.OK, toField.StatusCode);
        var changed = await world.Admin.ReadJsonAsync<JsonElement>(toField);
        Assert.Equal(world.FieldUser.Id, changed.GetProperty("coordinatorId").GetGuid());
        Assert.True(changed.GetProperty("coordinatorIsActive").GetBoolean());
    }
}
