using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.IntegrationTests.Tickets;
using ProteoSM.Application.Features.Problems;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Notifications;

namespace ProteoSM.Api.IntegrationTests.Problems;

[Collection(ApiCollection4.Name)]
public sealed class BulkCompleteTests(ApiFactory factory) : IAsyncLifetime
{
    private const string BulkSegment = "bulk-complete";
    private const string TicketsSegment = "tickets";
    private const string Resolution = "Sürücü güncellendi";
    private const string CompletedStatus = "completed";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task LinkAsync(ApiClient client, JsonElement problem, JsonElement ticket)
    {
        using var response = await client.PostAsync(ProblemWorld.PathOf(problem, TicketsSegment), new { ticketNumber = TicketWorld.NumberOf(ticket) });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<JsonElement> ResolveAsync(ApiClient client, JsonElement problem)
    {
        using var response = await client.PostAsync(ProblemWorld.PathOf(problem, "resolve"), new { version = ProblemWorld.VersionOf(problem), resolution = Resolution });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await client.ReadJsonAsync<JsonElement>(response);
    }

    /// <summary>A problem with <paramref name="incidents"/> linked, resolved unless <paramref name="resolve"/> is false.</summary>
    private static async Task<JsonElement> ProblemWithAsync(TicketWorld world, IEnumerable<JsonElement> incidents, bool resolve = true)
    {
        var problem = await ProblemWorld.CreateForTeamAsync(world.Desk, world.ServiceDesk.Id, "Yazıcı sürücüsü");
        foreach (var incident in incidents)
        {
            await LinkAsync(world.Admin, problem, incident);
        }

        return resolve ? await ResolveAsync(world.Desk, problem) : problem;
    }

    private static async Task<JsonElement> PreviewAsync(ApiClient client, JsonElement problem) =>
        await TicketWorld.ReadAsync(client, ProblemWorld.PathOf(problem, BulkSegment));

    private static object Body(IEnumerable<JsonElement> candidates, string resolution = Resolution) => new
    {
        resolution,
        tickets = candidates.Select(c => new { number = c.GetProperty("number").GetString(), version = c.GetProperty("version").GetUInt32() }).ToArray(),
    };

    private static async Task<JsonElement> CommitAsync(ApiClient client, JsonElement problem, object body)
    {
        using var response = await client.PostAsync(ProblemWorld.PathOf(problem, BulkSegment), body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await client.ReadJsonAsync<JsonElement>(response);
    }

    private static JsonElement[] Candidates(JsonElement preview) => [.. preview.GetProperty("tickets").EnumerateArray()];

    private static JsonElement Row(JsonElement result, JsonElement ticket) =>
        result.GetProperty("tickets").EnumerateArray().Single(r => r.GetProperty("number").GetString() == TicketWorld.NumberOf(ticket));

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();

    [Fact]
    public async Task Preview_marks_each_linked_incident_with_its_reason()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var open = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 1");
        var held = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 2");
        using (var hold = await world.Desk.PostAsync(TicketWorld.PathOf(held, "hold"), new { version = TicketWorld.VersionOf(held), reason = "vendor", note = (string?)null }))
        {
            Assert.Equal(HttpStatusCode.OK, hold.StatusCode);
        }

        var field = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 3");
        using (var transfer = await world.Desk.PostAsync(TicketWorld.PathOf(field, "transfer"), new
        {
            version = TicketWorld.VersionOf(field),
            teamId = world.FieldTeam.Id,
            assigneeId = world.FieldUser.Id,
            reason = "location",
            note = (string?)null,
        }))
        {
            Assert.Equal(HttpStatusCode.OK, transfer.StatusCode);
        }

        var problem = await ProblemWithAsync(world, [open, held, field]);

        var preview = await PreviewAsync(world.Desk, problem);

        Assert.Equal(Resolution, preview.GetProperty("resolution").GetString());
        Assert.Equal(BulkCompleteLimits.MaxTickets, preview.GetProperty("maxTickets").GetInt32());
        var byNumber = Candidates(preview).ToDictionary(c => c.GetProperty("number").GetString()!);
        Assert.True(byNumber[TicketWorld.NumberOf(open)].GetProperty("isEligible").GetBoolean());
        Assert.Equal(BulkCompleteReasons.OnHold, byNumber[TicketWorld.NumberOf(held)].GetProperty("reason").GetString());
        var hidden = byNumber[TicketWorld.NumberOf(field)];
        Assert.Equal(BulkCompleteReasons.NoAccess, hidden.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("requesterName").ValueKind);
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("version").ValueKind);
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("openTaskCount").ValueKind);
    }

    [Fact]
    public async Task Commit_completes_eligible_incidents_with_one_mail_each_and_one_audit_row()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var first = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 1");
        var second = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 2");
        var problem = await ProblemWithAsync(world, [first, second]);
        await using var db = factory.Database.CreateDbContext();
        var causeMailsBefore = await db.OutboxEvents.CountAsync(e => e.EventType == NotificationEventTypes.TicketCauseResolved, Ct);

        var result = await CommitAsync(world.Desk, problem, Body(Candidates(await PreviewAsync(world.Desk, problem))));

        Assert.Equal(2, result.GetProperty("completedCount").GetInt32());
        Assert.Equal(0, result.GetProperty("skippedCount").GetInt32());
        foreach (var ticket in new[] { first, second })
        {
            var detail = await TicketWorld.ReadAsync(world.Employee, TicketWorld.PathOf(ticket));
            Assert.Equal(CompletedStatus, detail.GetProperty("status").GetString());
            Assert.Equal(Resolution, detail.GetProperty("resolution").GetString());
        }

        Assert.Equal(2, await db.OutboxEvents.CountAsync(e => e.EventType == NotificationEventTypes.TicketCompleted, Ct));
        Assert.Equal(causeMailsBefore, await db.OutboxEvents.CountAsync(e => e.EventType == NotificationEventTypes.TicketCauseResolved, Ct));
        var problemId = problem.GetProperty("id").GetGuid();
        Assert.Equal(1, await db.AuditEvents.CountAsync(a => a.Action == AuditActions.ProblemBulkCompleted && a.EntityId == problemId, Ct));
    }

    [Fact]
    public async Task Changed_incident_is_skipped_and_the_rest_complete()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var stale = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 1");
        var fresh = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 2");
        var problem = await ProblemWithAsync(world, [stale, fresh]);
        var candidates = Candidates(await PreviewAsync(world.Desk, problem));
        var current = await TicketWorld.ReadAsync(world.Desk, TicketWorld.PathOf(stale));
        using (var start = await world.Desk.PostAsync(TicketWorld.PathOf(stale, "start"), new { version = TicketWorld.VersionOf(current) }))
        {
            Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        }

        var result = await CommitAsync(world.Desk, problem, Body(candidates));

        Assert.Equal(1, result.GetProperty("completedCount").GetInt32());
        Assert.Equal(BulkCompleteReasons.Changed, Row(result, stale).GetProperty("reason").GetString());
        Assert.True(Row(result, fresh).GetProperty("isCompleted").GetBoolean());
        var staleDetail = await TicketWorld.ReadAsync(world.Desk, TicketWorld.PathOf(stale));
        Assert.NotEqual(CompletedStatus, staleDetail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Second_run_completes_nothing_twice()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var ticket = await TicketWorld.CreateIncidentAsync(world.Employee);
        var problem = await ProblemWithAsync(world, [ticket]);
        var body = Body(Candidates(await PreviewAsync(world.Desk, problem)));
        await CommitAsync(world.Desk, problem, body);

        var again = await CommitAsync(world.Desk, problem, body);

        Assert.Equal(0, again.GetProperty("completedCount").GetInt32());
        Assert.Equal(BulkCompleteReasons.AlreadyClosed, Row(again, ticket).GetProperty("reason").GetString());
        await using var db = factory.Database.CreateDbContext();
        Assert.Equal(1, await db.OutboxEvents.CountAsync(e => e.EventType == NotificationEventTypes.TicketCompleted, Ct));
    }

    [Fact]
    public async Task Incident_not_linked_to_the_problem_is_never_completed()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var linked = await TicketWorld.CreateIncidentAsync(world.Employee, "Yazıcı 1");
        var outside = await TicketWorld.CreateIncidentAsync(world.Employee, "Başka arıza");
        var problem = await ProblemWithAsync(world, [linked]);
        var body = new
        {
            resolution = Resolution,
            tickets = new[] { new { number = TicketWorld.NumberOf(outside), version = TicketWorld.VersionOf(outside) } },
        };

        var result = await CommitAsync(world.Desk, problem, body);

        Assert.Equal(BulkCompleteReasons.NotLinked, Row(result, outside).GetProperty("reason").GetString());
        var detail = await TicketWorld.ReadAsync(world.Desk, TicketWorld.PathOf(outside));
        Assert.NotEqual(CompletedStatus, detail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Problem_that_is_not_resolved_is_refused()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var ticket = await TicketWorld.CreateIncidentAsync(world.Employee);
        var problem = await ProblemWithAsync(world, [ticket], resolve: false);

        using var preview = await world.Desk.GetAsync(ProblemWorld.PathOf(problem, BulkSegment));
        using var commit = await world.Desk.PostAsync(ProblemWorld.PathOf(problem, BulkSegment), new
        {
            resolution = Resolution,
            tickets = new[] { new { number = TicketWorld.NumberOf(ticket), version = TicketWorld.VersionOf(ticket) } },
        });

        Assert.Equal(HttpStatusCode.Conflict, preview.StatusCode);
        Assert.Equal(ErrorCodes.ProblemBulkNotResolved, await CodeOfAsync(preview));
        Assert.Equal(HttpStatusCode.Conflict, commit.StatusCode);
        var detail = await TicketWorld.ReadAsync(world.Desk, TicketWorld.PathOf(ticket));
        Assert.NotEqual(CompletedStatus, detail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task More_than_the_limit_is_refused()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var ticket = await TicketWorld.CreateIncidentAsync(world.Employee);
        var problem = await ProblemWithAsync(world, [ticket]);
        var tickets = Enumerable.Range(1, BulkCompleteLimits.MaxTickets + 1).Select(i => new { number = $"INC-2026-{i:D6}", version = 1u }).ToArray();

        using var response = await world.Desk.PostAsync(ProblemWorld.PathOf(problem, BulkSegment), new { resolution = Resolution, tickets });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Staff_outside_the_owner_team_gets_403_on_both_routes()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var ticket = await TicketWorld.CreateIncidentAsync(world.Employee);
        var problem = await ProblemWithAsync(world, [ticket]);

        using var preview = await world.Field.GetAsync(ProblemWorld.PathOf(problem, BulkSegment));
        using var commit = await world.Field.PostAsync(ProblemWorld.PathOf(problem, BulkSegment), new
        {
            resolution = Resolution,
            tickets = new[] { new { number = TicketWorld.NumberOf(ticket), version = TicketWorld.VersionOf(ticket) } },
        });

        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, commit.StatusCode);
    }

    [Fact]
    public async Task Employee_gets_404_on_both_routes()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var ticket = await TicketWorld.CreateIncidentAsync(world.Employee);
        var problem = await ProblemWithAsync(world, [ticket]);

        using var preview = await world.Employee.GetAsync(ProblemWorld.PathOf(problem, BulkSegment));
        using var commit = await world.Employee.PostAsync(ProblemWorld.PathOf(problem, BulkSegment), new
        {
            resolution = Resolution,
            tickets = new[] { new { number = TicketWorld.NumberOf(ticket), version = TicketWorld.VersionOf(ticket) } },
        });

        Assert.Equal(HttpStatusCode.NotFound, preview.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, commit.StatusCode);
    }
}
