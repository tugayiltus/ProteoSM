using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Domain.Catalog;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Services;

namespace ProteoSM.Api.IntegrationTests.Tickets;

/// <summary>Employee side of service options (ADR-0048): trimmed list, and requests created through an option.</summary>
[Collection(ApiCollection4.Name)]
public sealed class ServiceOptionRequestTests(ApiFactory factory) : IAsyncLifetime
{
    private const string OptionsPath = "/api/v1/reference/service-options";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Service> ServiceAsync(TicketWorld world, string name)
    {
        var service = Service.Create(name, "İç açıklama", world.FieldTeam.Id, DateTimeOffset.UtcNow);
        await TestData.SaveAsync(factory, db => db.Services.Add(service));
        return service;
    }

    private async Task<ServiceOption> OptionAsync(string title, RequestType type, Service? service)
    {
        var option = ServiceOption.Create(title, "Kısa açıklama", type.Id, service?.Id, 0);
        await TestData.SaveAsync(factory, db => db.ServiceOptions.Add(option));
        return option;
    }

    private async Task ChangeAsync(Action<Microsoft.EntityFrameworkCore.DbContext> change)
    {
        await using var db = factory.Database.CreateDbContext();
        change(db);
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<List<JsonElement>> ListAsync(ApiClient client)
    {
        using var response = await client.GetAsync(OptionsPath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. (await client.ReadJsonAsync<JsonElement>(response)).EnumerateArray()];
    }

    private static Task<HttpResponseMessage> RequestAsync(TicketWorld world, Guid requestTypeId, Guid? serviceOptionId) =>
        world.Employee.PostAsync(TicketWorld.RequestsPath, new { subject = "VPN lazım", description = "Evden çalışacağım", requestTypeId, serviceOptionId });

    private async Task<Guid?> ServiceIdOfAsync(JsonElement ticket)
    {
        await using var db = factory.Database.CreateDbContext();
        var number = TicketWorld.NumberOf(ticket);
        return await db.Tickets.Where(t => t.Number == number).Select(t => t.ServiceId).SingleAsync(Ct);
    }

    [Fact]
    public async Task Employee_option_list_has_no_internal_fields()
    {
        var world = await TicketWorld.CreateAsync(factory);
        await OptionAsync("VPN erişimi", world.NewLaptop, await ServiceAsync(world, "VPN"));

        var item = Assert.Single(await ListAsync(world.Employee));

        Assert.Equal(["id", "requestTypeId", "requestTypeName", "requiresApproval", "summary", "title"], item.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.True(item.GetProperty("requiresApproval").GetBoolean());
    }

    [Fact]
    public async Task Options_with_inactive_type_or_inactive_option_are_hidden()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var option = await OptionAsync("Yazılım kurulumu", world.Software, null);

        await ChangeAsync(db => db.Set<RequestType>().Attach(world.Software).Entity.Deactivate());
        var whileTypeInactive = await ListAsync(world.Employee);
        await ChangeAsync(db => db.Set<RequestType>().Attach(world.Software).Entity.Reactivate());
        var afterReactivate = await ListAsync(world.Employee);
        await ChangeAsync(db => db.Set<ServiceOption>().Attach(option).Entity.Deactivate());

        Assert.Empty(whileTypeInactive);
        Assert.Single(afterReactivate);
        Assert.Empty(await ListAsync(world.Employee));
    }

    [Fact]
    public async Task Employee_still_gets_404_on_service_routes()
    {
        var world = await TicketWorld.CreateAsync(factory);

        using var response = await world.Employee.GetAsync("/api/v1/services");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Request_with_option_sets_the_service()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        var option = await OptionAsync("VPN erişimi", world.NewLaptop, vpn);

        using var response = await RequestAsync(world, world.NewLaptop.Id, option.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var ticket = await world.Employee.ReadJsonAsync<JsonElement>(response);
        Assert.False(ticket.TryGetProperty("service", out _));
        Assert.Equal("on_hold", ticket.GetProperty("status").GetString());
        Assert.Equal(vpn.Id, await ServiceIdOfAsync(ticket));
    }

    [Fact]
    public async Task Mismatching_option_and_type_is_refused()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var option = await OptionAsync("VPN erişimi", world.NewLaptop, null);

        using var response = await RequestAsync(world, world.Software.Id, option.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ErrorCodes.ServiceOptionTypeMismatch, await ApiClient.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Inactive_option_is_refused()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var option = await OptionAsync("VPN erişimi", world.Software, null);
        await ChangeAsync(db => db.Set<ServiceOption>().Attach(option).Entity.Deactivate());

        using var response = await RequestAsync(world, world.Software.Id, option.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ErrorCodes.ServiceOptionInactive, await ApiClient.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Option_with_inactive_service_creates_ticket_without_service()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        var option = await OptionAsync("VPN erişimi", world.Software, vpn);
        await ChangeAsync(db => db.Set<Service>().Attach(vpn).Entity.SetActive(false, DateTimeOffset.UtcNow));

        using var response = await RequestAsync(world, world.Software.Id, option.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(await ServiceIdOfAsync(await world.Employee.ReadJsonAsync<JsonElement>(response)));
    }

    [Fact]
    public async Task Deactivating_an_option_keeps_existing_tickets()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        var option = await OptionAsync("VPN erişimi", world.Software, vpn);
        using var response = await RequestAsync(world, world.Software.Id, option.Id);
        var ticket = await world.Employee.ReadJsonAsync<JsonElement>(response);

        await ChangeAsync(db => db.Set<ServiceOption>().Attach(option).Entity.Deactivate());

        Assert.Equal(vpn.Id, await ServiceIdOfAsync(ticket));
    }
}
