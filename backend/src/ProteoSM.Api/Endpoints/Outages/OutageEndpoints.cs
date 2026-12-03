using Microsoft.AspNetCore.Http.HttpResults;
using ProteoSM.Api.Contracts;
using ProteoSM.Api.Http;
using ProteoSM.Application.Features.Outages;
using ProteoSM.Domain.Outages;

namespace ProteoSM.Api.Endpoints.Outages;

public sealed record DeclareOutageRequest(Guid ServiceId, Guid? CoordinatorId, Guid? LocationId, string? InternalNote, string? PublicText, string? TicketNumber);

public sealed record EditOutageRequest(uint Version, Guid CoordinatorId, Guid? LocationId, string? InternalNote, string? PublicText);

public sealed record OutageUpdateRequest(string Text);

public sealed record OutageTicketRequest(string TicketNumber);

/// <summary>Critical outages (ADR-0054): IT staff and admins only; employees get not found on every route.</summary>
internal static class OutageEndpoints
{
    private const string Tag = "Outages";
    private const string IdRoute = "/{id:guid}";
    private const string TicketsSegment = "tickets";
    private const string StatusParameter = "status";

    public static RouteGroupBuilder MapOutageEndpoints(this RouteGroupBuilder api)
    {
        var outages = api.MapGroup(ApiRoutes.Outages).WithTags(Tag).RequireAuthorization();
        Action(outages.MapPost("", async (DeclareOutageRequest r, DeclareOutageHandler h, CancellationToken ct) =>
        {
            var outage = await h.HandleAsync(
                new DeclareOutageCommand(r.ServiceId, r.CoordinatorId, r.LocationId, r.InternalNote, r.PublicText, r.TicketNumber), ct);
            return TypedResults.Created($"{ApiRoutes.V1}{ApiRoutes.Outages}/{outage.Id}", outage);
        }));
        outages.MapGet("", async (string? status, Guid? serviceId, ListOutagesHandler h, CancellationToken ct) =>
                TypedResults.Ok(await h.HandleAsync(new ListOutagesQuery(QueryParsing.ParseEnum<OutageStatus>(status, StatusParameter), serviceId), ct)))
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);
        outages.MapGet(IdRoute, async (Guid id, GetOutageHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new GetOutageQuery(id), ct))).ProducesProblem(StatusCodes.Status404NotFound);
        Action(outages.MapPut(IdRoute, async (Guid id, EditOutageRequest r, EditOutageHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new EditOutageCommand(id, r.Version, r.CoordinatorId, r.LocationId, r.InternalNote, r.PublicText), ct))));
        Action(outages.MapPost($"{IdRoute}/updates", async (Guid id, OutageUpdateRequest r, AddOutageUpdateHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new AddOutageUpdateCommand(id, r.Text), ct))));
        Action(outages.MapPost($"{IdRoute}/{TicketsSegment}", async (Guid id, OutageTicketRequest r, LinkOutageTicketHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new LinkOutageTicketCommand(id, r.TicketNumber), ct))));
        Action(outages.MapDelete($"{IdRoute}/{TicketsSegment}/{{ticketNumber}}", async (Guid id, string ticketNumber, UnlinkOutageTicketHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new UnlinkOutageTicketCommand(id, ticketNumber), ct))));
        Action(outages.MapPost($"{IdRoute}/end", async (Guid id, VersionRequest r, EndOutageHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new EndOutageCommand(id, r.Version), ct))));
        return outages;
    }

    private static void Action(RouteHandlerBuilder route) =>
        route.ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
}
