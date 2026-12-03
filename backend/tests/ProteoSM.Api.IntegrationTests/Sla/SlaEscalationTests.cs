using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.IntegrationTests.Tickets;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Application.Notifications;
using ProteoSM.Application.Sla;
using ProteoSM.Domain.Notifications;

namespace ProteoSM.Api.IntegrationTests.Sla;

/// <summary>
/// SLA escalation on breach (ADR-0051): one extra email to the team's or the global contact, an internal timeline
/// event with the delivery state, and no change to the ticket. A P3 incident starts on a Monday 10:00 and its first
/// response is due at 14:00; its resolution target is days away.
/// </summary>
public sealed class SlaEscalationTests(FakeClockApiFactory factory) : IClassFixture<FakeClockApiFactory>, IAsyncLifetime
{
    private const int Batch = 50;
    private const int ParallelTickets = 5;
    private const int PastDueMinutes = 241;
    private const int ForgottenDays = 14;
    private const string KindKey = "kind";
    private const string DeliveryStatusKey = "deliveryStatus";
    private const string EscalatedKind = "sla_escalated";
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);
    private static readonly DateTimeOffset FirstStart = new(2026, 10, 5, 7, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan OneWeek = TimeSpan.FromDays(7);

    private TicketWorld _world = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ResetAsync();
        var start = FirstStart;
        while (start <= factory.Clock.GetUtcNow())
        {
            start += OneWeek;
        }

        factory.Clock.SetUtcNow(start);
        _world = await TicketWorld.CreateAsync(factory);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<(int Warned, int Breached)> MonitorAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MonitorSlaHandler>().HandleAsync(Batch, Ct);
    }

    private async Task DispatchAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DispatchOutboxHandler>().HandleAsync(Batch * 2, Lease, Ct);
    }

    private async Task SetGlobalContactAsync(Guid? userId)
    {
        await using var db = factory.Database.CreateDbContext();
        var settings = await db.SystemSettings.SingleAsync(Ct);
        settings.Update(settings.LicenceNoticeDays, settings.WarrantyWindowDays, userId, factory.Clock.GetUtcNow());
        await db.SaveChangesAsync(Ct);
    }

    private async Task SetTeamContactAsync(Guid teamId, Guid? userId)
    {
        await using var db = factory.Database.CreateDbContext();
        var team = await db.Teams.SingleAsync(t => t.Id == teamId, Ct);
        team.SetEscalationContact(userId);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<OutboxEvent>> EscalationsAsync()
    {
        await using var db = factory.Database.CreateDbContext();
        return await db.OutboxEvents.AsNoTracking().Where(e => e.EventType == NotificationEventTypes.SlaEscalated).ToListAsync(Ct);
    }

    private async Task<List<Guid>> RecipientsAsync(string eventType)
    {
        await using var db = factory.Database.CreateDbContext();
        return await db.EmailDeliveries.AsNoTracking().Where(d => d.TemplateType == eventType).Select(d => d.RecipientUserId).ToListAsync(Ct);
    }

    private static async Task<List<JsonElement>> EscalationEventsAsync(ApiClient client, JsonElement ticket)
    {
        var timeline = await TicketWorld.ReadAsync(client, TicketWorld.PathOf(ticket, "timeline"));
        return [.. timeline.EnumerateArray().Where(e => e.GetProperty(KindKey).GetString() == EscalatedKind)];
    }

    private async Task<JsonElement> BreachedIncidentAsync()
    {
        var ticket = await TicketWorld.CreateIncidentAsync(_world.Employee);
        factory.Clock.Advance(TimeSpan.FromMinutes(PastDueMinutes));
        Assert.Equal((1, 1), await MonitorAsync());
        return ticket;
    }

    [Fact]
    public async Task Two_parallel_monitor_runs_write_one_escalation_per_breach()
    {
        for (var i = 0; i < ParallelTickets; i++)
        {
            await TicketWorld.CreateIncidentAsync(_world.Employee, subject: $"Yazıcı arızası {i}");
        }

        factory.Clock.Advance(TimeSpan.FromMinutes(PastDueMinutes));

        var results = await Task.WhenAll(MonitorAsync(), MonitorAsync());

        Assert.Equal(ParallelTickets, results.Sum(r => r.Breached));
        var escalations = await EscalationsAsync();
        Assert.Equal(ParallelTickets, escalations.Count);
        Assert.Equal(ParallelTickets, escalations.Select(e => e.TicketId).Distinct().Count());
    }

    [Fact]
    public async Task The_team_contact_overrides_the_global_one_and_each_breached_metric_escalates_once()
    {
        await SetGlobalContactAsync(_world.AdminUser.Id);
        await SetTeamContactAsync(_world.ServiceDesk.Id, _world.DeskUser.Id);
        var ticket = await TicketWorld.CreateIncidentAsync(_world.Employee);
        factory.Clock.Advance(TimeSpan.FromMinutes(PastDueMinutes));
        await MonitorAsync();
        await DispatchAsync();
        factory.Clock.Advance(TimeSpan.FromDays(ForgottenDays));
        await MonitorAsync();
        await DispatchAsync();
        // Two weeks on, the sessions have expired: sign in again with fresh clients.
        var desk = ApiClient.Create(factory);
        await desk.LoginAsync("desk@example.com");
        var employee = ApiClient.Create(factory);
        await employee.LoginAsync("ayse@example.com");

        Assert.Equal([_world.DeskUser.Id, _world.DeskUser.Id], await RecipientsAsync(NotificationEventTypes.SlaEscalated));
        var events = await EscalationEventsAsync(desk, ticket);
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal(EscalationDeliveryStatuses.Queued, e.GetProperty(DeliveryStatusKey).GetString()));
        Assert.Equal(
            ["first_response", "resolution"],
            events.Select(e => e.GetProperty("data").GetProperty("metric").GetString()).Order(StringComparer.Ordinal));
        Assert.Equal("internal", events[0].GetProperty("visibility").GetString());
        Assert.Empty(await EscalationEventsAsync(employee, ticket));
    }

    [Fact]
    public async Task An_inactive_contact_is_skipped_with_a_reason_and_the_breach_mail_still_goes()
    {
        await SetGlobalContactAsync(_world.AdminUser.Id);
        await using (var db = factory.Database.CreateDbContext())
        {
            var admin = await db.Users.SingleAsync(u => u.Id == _world.AdminUser.Id, Ct);
            admin.Deactivate(factory.Clock.GetUtcNow());
            await db.SaveChangesAsync(Ct);
        }

        var ticket = await BreachedIncidentAsync();
        await DispatchAsync();

        var escalation = Assert.Single(await EscalationsAsync());
        Assert.Equal((OutboxStatus.Skipped, EscalationRecipient.ContactInactive), (escalation.Status, escalation.SkipReason));
        Assert.Empty(await RecipientsAsync(NotificationEventTypes.SlaEscalated));
        Assert.Contains(_world.DeskUser.Id, await RecipientsAsync(NotificationEventTypes.SlaBreached));
        var shown = Assert.Single(await EscalationEventsAsync(_world.Desk, ticket));
        Assert.Equal(EscalationDeliveryStatuses.Skipped, shown.GetProperty(DeliveryStatusKey).GetString());
        Assert.Equal(EscalationRecipient.ContactInactive, shown.GetProperty("data").GetProperty("reason").GetString());
    }

    [Fact]
    public async Task A_contact_who_cannot_work_the_ticket_gets_nothing()
    {
        await SetGlobalContactAsync(_world.FieldUser.Id);

        var ticket = await BreachedIncidentAsync();
        await DispatchAsync();

        var escalation = Assert.Single(await EscalationsAsync());
        Assert.Equal((OutboxStatus.Skipped, EscalationRecipient.ContactNoAccess), (escalation.Status, escalation.SkipReason));
        await using var db = factory.Database.CreateDbContext();
        Assert.False(await db.EmailDeliveries.AnyAsync(d => d.RecipientUserId == _world.FieldUser.Id, Ct));
        Assert.Equal(
            EscalationRecipient.ContactNoAccess,
            Assert.Single(await EscalationEventsAsync(_world.Desk, ticket)).GetProperty("data").GetProperty("reason").GetString());
    }

    [Fact]
    public async Task No_contact_skips_without_a_timeline_event()
    {
        var ticket = await BreachedIncidentAsync();
        await DispatchAsync();

        var escalation = Assert.Single(await EscalationsAsync());
        Assert.Equal((OutboxStatus.Skipped, EscalationRecipient.NoContact), (escalation.Status, escalation.SkipReason));
        Assert.Empty(await EscalationEventsAsync(_world.Desk, ticket));
    }

    [Fact]
    public async Task The_timeline_follows_the_delivery_to_sent_or_failed()
    {
        await SetGlobalContactAsync(_world.AdminUser.Id);
        var ticket = await BreachedIncidentAsync();
        await DispatchAsync();

        await using var db = factory.Database.CreateDbContext();
        var escalations = db.EmailDeliveries.Where(d => d.TemplateType == NotificationEventTypes.SlaEscalated);
        await escalations.ExecuteUpdateAsync(set => set.SetProperty(d => d.Status, DeliveryStatus.Failed), Ct);
        Assert.Equal(EscalationDeliveryStatuses.Failed, Assert.Single(await EscalationEventsAsync(_world.Admin, ticket)).GetProperty(DeliveryStatusKey).GetString());

        await escalations.ExecuteUpdateAsync(set => set.SetProperty(d => d.Status, DeliveryStatus.Sent), Ct);
        Assert.Equal(EscalationDeliveryStatuses.Sent, Assert.Single(await EscalationEventsAsync(_world.Admin, ticket)).GetProperty(DeliveryStatusKey).GetString());
    }

    [Fact]
    public async Task Escalation_never_changes_the_team_assignee_or_priority()
    {
        await SetGlobalContactAsync(_world.AdminUser.Id);
        var created = await TicketWorld.CreateIncidentAsync(_world.Employee);
        factory.Clock.Advance(TimeSpan.FromMinutes(PastDueMinutes));
        await MonitorAsync();
        await DispatchAsync();

        var after = await TicketWorld.ReadAsync(_world.Desk, TicketWorld.PathOf(created));
        foreach (var field in new[] { "teamId", "assigneeId", "priority" })
        {
            Assert.Equal(created.GetProperty(field).ToString(), after.GetProperty(field).ToString());
        }
    }

    [Fact]
    public async Task A_paused_timer_never_escalates()
    {
        await SetGlobalContactAsync(_world.AdminUser.Id);
        await _world.CreateRequestAsync(_world.Employee, approval: true);
        factory.Clock.Advance(TimeSpan.FromDays(ForgottenDays));

        // Only the running first-response timer breaches; the resolution timer waits for the approval.
        Assert.Equal((1, 1), await MonitorAsync());

        Assert.Single(await EscalationsAsync());
    }
}
