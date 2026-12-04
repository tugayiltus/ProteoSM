using System.Net;
using System.Text.Json;
using ProteoSM.Api.IntegrationTests.Infrastructure;
using ProteoSM.Api.IntegrationTests.Services;
using ProteoSM.Api.IntegrationTests.Tickets;
using ProteoSM.Application.Features.Problems;
using ProteoSM.Domain.Knowledge;

namespace ProteoSM.Api.IntegrationTests.Problems;

[Collection(ApiCollection2.Name)]
public sealed class TicketKnownErrorTests(ApiFactory factory) : IAsyncLifetime
{
    private const string KnownErrorsSegment = "known-errors";
    private const string ServiceSegment = "service";
    private const string KnownErrorAction = "known-error";
    private const string ArticleSegment = "article";
    private const string RootCause = "Sertifika süresi doldu";
    private const string Workaround = "Sertifikayı yenileyin";

    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<Guid> ServiceAsync(TicketWorld world, string name)
    {
        using var response = await world.Admin.PostAsync(ServiceWorld.AdminServicesPath, new { name, ownerTeamId = world.ServiceDesk.Id });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return ServiceWorld.Id(await world.Admin.ReadJsonAsync<JsonElement>(response));
    }

    private static async Task<JsonElement> PutServiceAsync(ApiClient client, string recordPath, uint version, Guid serviceId)
    {
        using var response = await client.PutAsync($"{recordPath}/{ServiceSegment}", new { serviceId, version });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await client.ReadJsonAsync<JsonElement>(response);
    }

    private static async Task<JsonElement> IncidentOnAsync(TicketWorld world, Guid serviceId)
    {
        var ticket = await TicketWorld.CreateIncidentAsync(world.Employee);
        var path = TicketWorld.PathOf(ticket);
        var current = await TicketWorld.ReadAsync(world.Desk, path);
        await PutServiceAsync(world.Desk, path, TicketWorld.VersionOf(current), serviceId);
        return ticket;
    }

    private static async Task<JsonElement> ProblemOnAsync(TicketWorld world, Guid serviceId, string title, bool knownError = true)
    {
        var problem = await ProblemWorld.CreateForTeamAsync(world.Desk, world.ServiceDesk.Id, title);
        problem = await PutServiceAsync(world.Desk, ProblemWorld.PathOf(problem), ProblemWorld.VersionOf(problem), serviceId);
        if (!knownError)
        {
            return problem;
        }

        using var edit = await world.Desk.PutAsync(ProblemWorld.PathOf(problem), ProblemWorld.EditBody(problem, RootCause, Workaround));
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var edited = await world.Desk.ReadJsonAsync<JsonElement>(edit);
        using var known = await world.Desk.PostAsync(ProblemWorld.PathOf(edited, KnownErrorAction), new { version = ProblemWorld.VersionOf(edited) });
        Assert.Equal(HttpStatusCode.OK, known.StatusCode);
        return await world.Desk.ReadJsonAsync<JsonElement>(known);
    }

    private static async Task<Guid> ArticleAsync(TicketWorld world, JsonElement problem)
    {
        using var response = await world.Desk.PostAsync(ProblemWorld.PathOf(problem, ArticleSegment), new { version = ProblemWorld.VersionOf(problem) });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await world.Desk.ReadJsonAsync<JsonElement>(response)).GetProperty("articleId").GetGuid();
    }

    /// <summary>Publishes the draft for employees straight in the database; the article flow has its own tests.</summary>
    private Task PublishForEmployeesAsync(TicketWorld world, Guid articleId) =>
        TestData.SaveAsync(factory, db =>
        {
            var article = db.KnowledgeArticles.Single(a => a.Id == articleId);
            var now = DateTimeOffset.UtcNow;
            article.Update(article.Title, article.Summary, article.Body, article.CategoryId, null, ArticleVisibility.Employees, world.DeskUser.Id, now);
            article.Publish(world.DeskUser.Id, now);
        });

    private static Task<JsonElement> KnownErrorsAsync(ApiClient client, JsonElement ticket) =>
        TicketWorld.ReadAsync(client, TicketWorld.PathOf(ticket, KnownErrorsSegment));

    private static string[] Numbers(JsonElement result) =>
        [.. result.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("number").GetString()!)];

    [Fact]
    public async Task Lists_only_known_errors_of_the_incident_service_without_a_public_article()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        var mail = await ServiceAsync(world, "E-posta");
        var match = await ProblemOnAsync(world, vpn, "VPN sertifika hatası");
        await ProblemOnAsync(world, vpn, "VPN yavaş", knownError: false);
        await ProblemOnAsync(world, mail, "Posta kutusu dolu");
        await ArticleAsync(world, match);
        var ticket = await IncidentOnAsync(world, vpn);

        var result = await KnownErrorsAsync(world.Desk, ticket);

        Assert.Equal(1, result.GetProperty("total").GetInt32());
        Assert.Equal([ProblemWorld.NumberOf(match)], Numbers(result));
        var item = result.GetProperty("items")[0];
        Assert.Equal(Workaround, item.GetProperty("workaround").GetString());
        Assert.NotEqual(JsonValueKind.Null, item.GetProperty("articleId").ValueKind);
        Assert.False(item.GetProperty("articleIsPublic").GetBoolean());
    }

    [Fact]
    public async Task Published_employee_article_is_marked_public_on_the_card_and_the_problem()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        var problem = await ProblemOnAsync(world, vpn, "VPN sertifika hatası");
        var articleId = await ArticleAsync(world, problem);
        await PublishForEmployeesAsync(world, articleId);
        var ticket = await IncidentOnAsync(world, vpn);

        var item = (await KnownErrorsAsync(world.Desk, ticket)).GetProperty("items")[0];
        var detail = await TicketWorld.ReadAsync(world.Desk, ProblemWorld.PathOf(problem));

        Assert.True(item.GetProperty("articleIsPublic").GetBoolean());
        Assert.Equal(articleId, item.GetProperty("articleId").GetGuid());
        Assert.True(detail.GetProperty("articleIsPublic").GetBoolean());
    }

    [Fact]
    public async Task Incident_without_a_service_gets_no_suggestions()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        await ProblemOnAsync(world, vpn, "VPN sertifika hatası");
        var ticket = await TicketWorld.CreateIncidentAsync(world.Employee);

        var result = await KnownErrorsAsync(world.Desk, ticket);

        Assert.Equal(0, result.GetProperty("total").GetInt32());
        Assert.Empty(Numbers(result));
    }

    [Fact]
    public async Task Shows_the_newest_known_errors_up_to_the_limit_and_counts_all()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        var created = new List<string>();
        for (var i = 0; i <= GetTicketKnownErrorsHandler.Limit; i++)
        {
            created.Add(ProblemWorld.NumberOf(await ProblemOnAsync(world, vpn, $"VPN hatası {i}")));
        }

        var ticket = await IncidentOnAsync(world, vpn);

        var result = await KnownErrorsAsync(world.Desk, ticket);

        Assert.Equal(GetTicketKnownErrorsHandler.Limit + 1, result.GetProperty("total").GetInt32());
        Assert.Equal([.. Enumerable.Reverse(created).Take(GetTicketKnownErrorsHandler.Limit)], Numbers(result));
    }

    [Fact]
    public async Task Employee_gets_404()
    {
        var world = await TicketWorld.CreateAsync(factory);
        var vpn = await ServiceAsync(world, "VPN");
        await ProblemOnAsync(world, vpn, "VPN sertifika hatası");
        var ticket = await IncidentOnAsync(world, vpn);

        using var response = await world.Employee.GetAsync(TicketWorld.PathOf(ticket, KnownErrorsSegment));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
