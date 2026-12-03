using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.IntegrationTests.Tickets;
using ProteoSM.Domain.Catalog;
using ProteoSM.Domain.Services;

namespace ProteoSM.Api.IntegrationTests.Sla;

/// <summary>Service-specific SLA targets (ADR-0050): precedence, the 7/24 calendar, versions and re-targeting.</summary>
public sealed class ServiceSlaTests(FakeClockApiFactory factory) : IClassFixture<FakeClockApiFactory>, IAsyncLifetime
{
    private const string PolicyPath = "/api/v1/admin/sla/policy";
    private const string FirstResponse = "first_response";
    private const string Resolution = "resolution";
    private const int ServiceFirstResponseMinutes = 30;
    private const int ServiceResolutionMinutes = 240;
    private const int RequestTypeMinutes = 45;
    private const int WarningPercent = 75;
    private const int SecondsPerMinute = 60;

    // A FakeTimeProvider only moves forward, so each test starts on the next free Saturday 23:50 Istanbul (20:50 UTC),
    // outside the company's working week.
    private static readonly DateTimeOffset FirstStart = new(2026, 10, 10, 20, 50, 0, TimeSpan.Zero);
    private static readonly TimeSpan OneWeek = TimeSpan.FromDays(7);

    private DateTimeOffset _start;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        _start = FirstStart;
        while (_start <= factory.Clock.GetUtcNow())
        {
            _start += OneWeek;
        }

        factory.Clock.SetUtcNow(_start);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<(TicketWorld World, Service Vpn, ServiceOption Option)> ArrangeAsync()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = Service.Create("VPN", "İç açıklama", world.FieldTeam.Id, DateTimeOffset.UtcNow);
        var option = ServiceOption.Create("VPN erişimi", "Kısa açıklama", world.Software.Id, vpn.Id, 0);
        await TestData.SaveAsync(factory, db =>
        {
            db.Services.Add(vpn);
            db.ServiceOptions.Add(option);
        });
        return (world, vpn, option);
    }

    private static object ServiceRow(Guid serviceId, string priority, string metric, int minutes, bool alwaysOpen = true) =>
        new { kind = "request", priority, requestTypeId = (Guid?)null, serviceId, metric, targetMinutes = minutes, warningPercent = WarningPercent, alwaysOpen };

    private static object[] ServiceRows(Guid serviceId, params string[] priorities) =>
        [.. priorities.SelectMany(p => new[]
        {
            ServiceRow(serviceId, p, FirstResponse, ServiceFirstResponseMinutes),
            ServiceRow(serviceId, p, Resolution, ServiceResolutionMinutes),
        })];

    /// <summary>The current policy's default and request-type rows (service rows dropped) plus <paramref name="extra"/>.</summary>
    private static async Task<HttpResponseMessage> SavePolicyAsync(ApiClient admin, params object[] extra)
    {
        using var current = await admin.GetAsync(PolicyPath);
        var policy = await admin.ReadJsonAsync<JsonElement>(current);
        var targets = policy.GetProperty("targets").EnumerateArray()
            .Where(t => t.GetProperty("serviceId").ValueKind == JsonValueKind.Null)
            .Select(t => (object)JsonNode.Parse(t.GetRawText())!)
            .Concat(extra)
            .ToList();
        var pauseRules = JsonNode.Parse(policy.GetProperty("pauseRules").GetRawText());
        return await admin.PostAsync(PolicyPath, new { targets, pauseRules });
    }

    private static async Task SavePolicyOkAsync(ApiClient admin, params object[] extra)
    {
        using var response = await SavePolicyAsync(admin, extra);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<JsonElement> RequestAsync(TicketWorld world, Guid? serviceOptionId, Guid? requestTypeId = null)
    {
        using var response = await world.Employee.PostAsync(
            TicketWorld.RequestsPath,
            new { subject = "VPN lazım", description = "Evden çalışacağım", requestTypeId = requestTypeId ?? world.Software.Id, serviceOptionId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await world.Employee.ReadJsonAsync<JsonElement>(response);
    }

    private static JsonElement Metric(JsonElement ticket, string metric) =>
        ticket.GetProperty("sla").EnumerateArray().Single(s => s.GetProperty("metric").GetString() == metric);

    private static void AssertRule(JsonElement timer, string rule, bool alwaysOpen)
    {
        Assert.Equal(rule, timer.GetProperty("rule").GetString());
        Assert.Equal(alwaysOpen, timer.GetProperty("alwaysOpen").GetBoolean());
    }

    private static async Task<JsonElement> ChangePriorityToP2Async(TicketWorld world, JsonElement ticket)
    {
        var detail = await TicketWorld.ReadAsync(world.Admin, TicketWorld.PathOf(ticket));
        using var response = await world.Admin.PostAsync(
            TicketWorld.PathOf(ticket, "priority"), new { version = TicketWorld.VersionOf(detail), impact = "high", urgency = "medium", reason = "Tüm ekip etkileniyor" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await TicketWorld.ReadAsync(world.Admin, TicketWorld.PathOf(ticket));
    }

    [Fact]
    public async Task Always_open_service_target_runs_through_the_weekend_night()
    {
        var (world, vpn, option) = await ArrangeAsync();
        await SavePolicyOkAsync(world.Admin, ServiceRows(vpn.Id, "p1", "p2", "p3", "p4"));

        var ticket = await RequestAsync(world, option.Id);

        var first = Metric(ticket, FirstResponse);
        AssertRule(first, "service", alwaysOpen: true);
        Assert.Equal(_start.AddMinutes(ServiceFirstResponseMinutes), first.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(ServiceFirstResponseMinutes * SecondsPerMinute, first.GetProperty("remainingSeconds").GetInt64());
    }

    [Fact]
    public async Task A_service_without_targets_uses_the_default()
    {
        var (world, _, option) = await ArrangeAsync();
        var other = Service.Create("SAP", null, world.FieldTeam.Id, DateTimeOffset.UtcNow);
        await TestData.SaveAsync(factory, db => db.Services.Add(other));
        await SavePolicyOkAsync(world.Admin, ServiceRows(other.Id, "p1", "p2", "p3", "p4"));

        var ticket = await RequestAsync(world, option.Id);

        AssertRule(Metric(ticket, FirstResponse), "default", alwaysOpen: false);
    }

    [Fact]
    public async Task Request_type_target_wins_over_the_service_target()
    {
        var (world, vpn, option) = await ArrangeAsync();
        var typeRows = new[] { "p1", "p2", "p3", "p4" }.SelectMany(p => new[] { FirstResponse, Resolution }.Select(m => (object)new
        {
            kind = "request",
            priority = p,
            requestTypeId = (Guid?)world.Software.Id,
            serviceId = (Guid?)null,
            metric = m,
            targetMinutes = RequestTypeMinutes,
            warningPercent = WarningPercent,
            alwaysOpen = false,
        }));
        await SavePolicyOkAsync(world.Admin, [.. ServiceRows(vpn.Id, "p1", "p2", "p3", "p4"), .. typeRows]);

        var ticket = await RequestAsync(world, option.Id);

        var first = Metric(ticket, FirstResponse);
        AssertRule(first, "request_type", alwaysOpen: false);
        Assert.Equal(RequestTypeMinutes * SecondsPerMinute, first.GetProperty("remainingSeconds").GetInt64());
    }

    [Fact]
    public async Task A_running_timer_keeps_its_service_target_after_a_version_without_it()
    {
        var (world, vpn, option) = await ArrangeAsync();
        await SavePolicyOkAsync(world.Admin, ServiceRows(vpn.Id, "p1", "p2", "p3", "p4"));
        var running = await RequestAsync(world, option.Id);

        await SavePolicyOkAsync(world.Admin);
        var later = await RequestAsync(world, option.Id);

        AssertRule(Metric(await TicketWorld.ReadAsync(world.Admin, TicketWorld.PathOf(running)), FirstResponse), "service", alwaysOpen: true);
        AssertRule(Metric(later, FirstResponse), "default", alwaysOpen: false);
    }

    [Fact]
    public async Task Priority_change_takes_the_service_target_of_the_instance_version()
    {
        var (world, vpn, option) = await ArrangeAsync();
        await SavePolicyOkAsync(world.Admin, ServiceRows(vpn.Id, "p2"));
        var ticket = await RequestAsync(world, option.Id);
        AssertRule(Metric(ticket, FirstResponse), "default", alwaysOpen: false);

        var changed = await ChangePriorityToP2Async(world, ticket);

        Assert.Equal("p2", changed.GetProperty("priority").GetString());
        var first = Metric(changed, FirstResponse);
        AssertRule(first, "service", alwaysOpen: true);
        Assert.Equal(_start.AddMinutes(ServiceFirstResponseMinutes), first.GetProperty("dueAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Setting_the_service_after_creation_does_not_retarget_running_timers()
    {
        var (world, vpn, _) = await ArrangeAsync();
        await SavePolicyOkAsync(world.Admin, ServiceRows(vpn.Id, "p1", "p2", "p3", "p4"));
        var ticket = await RequestAsync(world, null);
        var detail = await TicketWorld.ReadAsync(world.Admin, TicketWorld.PathOf(ticket));

        using var response = await world.Admin.PutAsync(TicketWorld.PathOf(ticket, "service"), new { serviceId = vpn.Id, version = TicketWorld.VersionOf(detail) });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertRule(Metric(await TicketWorld.ReadAsync(world.Admin, TicketWorld.PathOf(ticket)), FirstResponse), "default", alwaysOpen: false);
    }

    [Fact]
    public async Task Policy_refuses_bad_service_rows()
    {
        var (world, vpn, _) = await ArrangeAsync();
        var noService = new { kind = "request", priority = "p2", requestTypeId = (Guid?)null, serviceId = (Guid?)null, metric = FirstResponse, targetMinutes = 30, warningPercent = WarningPercent, alwaysOpen = true };
        var both = new { kind = "request", priority = "p2", requestTypeId = (Guid?)world.Software.Id, serviceId = (Guid?)vpn.Id, metric = FirstResponse, targetMinutes = 30, warningPercent = WarningPercent, alwaysOpen = false };
        var duplicate = ServiceRow(vpn.Id, "p2", FirstResponse, ServiceFirstResponseMinutes);

        using var alwaysWithoutService = await SavePolicyAsync(world.Admin, noService);
        using var serviceAndType = await SavePolicyAsync(world.Admin, both);
        using var twice = await SavePolicyAsync(world.Admin, duplicate, duplicate);
        using var unknown = await SavePolicyAsync(world.Admin, ServiceRow(Guid.NewGuid(), "p2", FirstResponse, ServiceFirstResponseMinutes));

        Assert.Equal(HttpStatusCode.BadRequest, alwaysWithoutService.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, serviceAndType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Policy_returns_service_rows_and_an_inactive_service_row_can_be_saved_again()
    {
        var (world, vpn, _) = await ArrangeAsync();
        await SavePolicyOkAsync(world.Admin, ServiceRow(vpn.Id, "p2", FirstResponse, ServiceFirstResponseMinutes));
        await TestData.SaveAsync(factory, db => db.Services.Attach(vpn).Entity.SetActive(false, DateTimeOffset.UtcNow));

        using var again = await SavePolicyAsync(world.Admin, ServiceRow(vpn.Id, "p2", FirstResponse, ServiceFirstResponseMinutes));

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var saved = await world.Admin.ReadJsonAsync<JsonElement>(again);
        var row = Assert.Single(saved.GetProperty("targets").EnumerateArray(), t => t.GetProperty("serviceId").ValueKind != JsonValueKind.Null);
        Assert.Equal(vpn.Id, row.GetProperty("serviceId").GetGuid());
        Assert.True(row.GetProperty("alwaysOpen").GetBoolean());
    }
}
