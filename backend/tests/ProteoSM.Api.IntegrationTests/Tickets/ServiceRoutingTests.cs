using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Catalog;
using ProteoSM.Domain.Organization;
using ProteoSM.Domain.Services;
using ProteoSM.Domain.Tickets;
using ProteoSM.Domain.Users;

namespace ProteoSM.Api.IntegrationTests.Tickets;

/// <summary>Service-based routing at creation: a request option's service sends the ticket to the service's owner team.</summary>
[Collection(ApiCollection3.Name)]
public sealed class ServiceRoutingTests(ApiFactory factory) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<(TicketWorld World, Service Service, ServiceOption Option)> ArrangeAsync()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var service = Service.Create("VPN", "İç açıklama", world.FieldTeam.Id, DateTimeOffset.UtcNow);
        var option = ServiceOption.Create("VPN erişimi", "Kısa açıklama", world.Software.Id, service.Id, 0);
        await TestData.SaveAsync(factory, db =>
        {
            db.Services.Add(service);
            db.ServiceOptions.Add(option);
        });
        return (world, service, option);
    }

    private async Task ChangeAsync(Action<DbContext> change)
    {
        await using var db = factory.Database.CreateDbContext();
        change(db);
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<JsonElement> RequestAsync(TicketWorld world, Guid? serviceOptionId, object? extra = null)
    {
        object body = extra is null
            ? new { subject = "VPN lazım", description = "Evden çalışacağım", requestTypeId = world.Software.Id, serviceOptionId }
            : new { subject = "VPN lazım", description = "Evden çalışacağım", requestTypeId = world.Software.Id, serviceOptionId, teamId = extra };
        using var response = await world.Employee.PostAsync(TicketWorld.RequestsPath, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await world.Employee.ReadJsonAsync<JsonElement>(response);
    }

    private async Task<(Guid TeamId, Guid? ServiceId, List<(Visibility Visibility, string Data)> Routed)> StoredAsync(JsonElement ticket)
    {
        await using var db = factory.Database.CreateDbContext();
        var number = TicketWorld.NumberOf(ticket);
        var stored = await db.Set<Ticket>().Where(t => t.Number == number).Select(t => new { t.Id, t.TeamId, t.ServiceId }).SingleAsync(Ct);
        var routed = await db.Set<TicketEvent>().Where(e => e.TicketId == stored.Id && e.Kind == TicketEventKind.Routed)
            .Select(e => new { e.Visibility, e.DataJson }).ToListAsync(Ct);
        return (stored.TeamId, stored.ServiceId, [.. routed.Select(e => (e.Visibility, e.DataJson))]);
    }

    private static void AssertRouted(List<(Visibility Visibility, string Data)> routed, string routedBy, string? reason)
    {
        var (visibility, data) = Assert.Single(routed);
        Assert.Equal(Visibility.Internal, visibility);
        using var json = JsonDocument.Parse(data);
        Assert.Equal(routedBy, json.RootElement.GetProperty("routedBy").GetString());
        var reasonValue = json.RootElement.GetProperty("reason");
        Assert.Equal(reason, reasonValue.ValueKind == JsonValueKind.Null ? null : reasonValue.GetString());
    }

    [Fact]
    public async Task Option_service_routes_to_the_owner_team()
    {
        var (world, service, option) = await ArrangeAsync();

        var (teamId, serviceId, routed) = await StoredAsync(await RequestAsync(world, option.Id));

        Assert.Equal(world.FieldTeam.Id, teamId);
        Assert.Equal(service.Id, serviceId);
        AssertRouted(routed, "service", null);
    }

    [Fact]
    public async Task Without_a_service_the_default_team_takes_the_ticket_and_no_routing_is_recorded()
    {
        var (world, _, _) = await ArrangeAsync();
        var plain = ServiceOption.Create("Program kurulumu", null, world.Software.Id, null, 1);
        await TestData.SaveAsync(factory, db => db.ServiceOptions.Add(plain));

        var withoutOption = await StoredAsync(await RequestAsync(world, null));
        var optionWithoutService = await StoredAsync(await RequestAsync(world, plain.Id));

        Assert.Equal(world.ServiceDesk.Id, withoutOption.TeamId);
        Assert.Empty(withoutOption.Routed);
        Assert.Equal(world.ServiceDesk.Id, optionWithoutService.TeamId);
        Assert.Empty(optionWithoutService.Routed);
    }

    [Fact]
    public async Task Inactive_owner_team_falls_back_to_the_default_team()
    {
        var (world, service, option) = await ArrangeAsync();
        await ChangeAsync(db => db.Set<Team>().Attach(world.FieldTeam).Entity.Deactivate());

        var (teamId, serviceId, routed) = await StoredAsync(await RequestAsync(world, option.Id));

        Assert.Equal(world.ServiceDesk.Id, teamId);
        Assert.Equal(service.Id, serviceId);
        AssertRouted(routed, "default", "team_inactive");
    }

    [Fact]
    public async Task Owner_team_without_an_active_member_falls_back_to_the_default_team()
    {
        var (world, _, option) = await ArrangeAsync();
        await ChangeAsync(db => db.Set<User>().Attach(world.FieldUser).Entity.Deactivate(DateTimeOffset.UtcNow));

        var (teamId, _, routed) = await StoredAsync(await RequestAsync(world, option.Id));

        Assert.Equal(world.ServiceDesk.Id, teamId);
        AssertRouted(routed, "default", "team_empty");
    }

    [Fact]
    public async Task Inactive_service_falls_back_and_is_not_stored()
    {
        var (world, service, option) = await ArrangeAsync();
        await ChangeAsync(db => db.Set<Service>().Attach(service).Entity.SetActive(false, DateTimeOffset.UtcNow));

        var (teamId, serviceId, routed) = await StoredAsync(await RequestAsync(world, option.Id));

        Assert.Equal(world.ServiceDesk.Id, teamId);
        Assert.Null(serviceId);
        AssertRouted(routed, "default", "service_inactive");
    }

    [Fact]
    public async Task A_team_sent_by_the_client_is_ignored()
    {
        var (world, _, _) = await ArrangeAsync();

        var (teamId, _, _) = await StoredAsync(await RequestAsync(world, null, extra: world.FieldTeam.Id));

        Assert.Equal(world.ServiceDesk.Id, teamId);
    }

    [Fact]
    public async Task Routing_to_the_owner_team_works_without_a_default_intake_team()
    {
        var (world, _, option) = await ArrangeAsync();
        await ChangeAsync(db => db.Set<Team>().Attach(world.ServiceDesk).Entity.ClearDefaultIntake());

        var (teamId, _, _) = await StoredAsync(await RequestAsync(world, option.Id));

        Assert.Equal(world.FieldTeam.Id, teamId);
    }

    [Fact]
    public async Task Changing_the_service_later_keeps_the_team()
    {
        var (world, _, option) = await ArrangeAsync();
        var other = Service.Create("SAP", "İç açıklama", world.ServiceDesk.Id, DateTimeOffset.UtcNow);
        await TestData.SaveAsync(factory, db => db.Services.Add(other));
        var created = await RequestAsync(world, option.Id);

        var detail = await TicketWorld.ReadAsync(world.Field, TicketWorld.PathOf(created));
        using var response = await world.Field.PutAsync(TicketWorld.PathOf(created, "service"), new { serviceId = other.Id, version = TicketWorld.VersionOf(detail) });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var (teamId, serviceId, _) = await StoredAsync(created);
        Assert.Equal(world.FieldTeam.Id, teamId);
        Assert.Equal(other.Id, serviceId);
        await using var db = factory.Database.CreateDbContext();
        Assert.False(await db.Set<TicketEvent>().AnyAsync(e => e.Kind == TicketEventKind.Transferred, Ct));
    }
}
