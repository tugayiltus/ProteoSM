using ProteoSM.Api.Http;
using ProteoSM.Application.Common.Paging;
using ProteoSM.Application.Features.Email.Inbound;
using ProteoSM.Domain.Email;

namespace ProteoSM.Api.Endpoints.Email;

public sealed record AttachInboundMessageRequest(string TicketNumber, uint Version);

public sealed record DiscardInboundMessageRequest(string Note, uint Version);

/// <summary>The inbound mail review queue (ADR-0056): admins and default intake team members; others get not found.</summary>
internal static class InboundMailEndpoints
{
    private const string Tag = "Inbound mail";
    private const string IdRoute = "/{id:guid}";
    private const string StatusParameter = "status";

    public static RouteGroupBuilder MapInboundMailEndpoints(this RouteGroupBuilder api)
    {
        var messages = api.MapGroup(ApiRoutes.InboundMail).WithTags(Tag).RequireAuthorization();
        messages.MapGet("", async (string? status, int? page, int? pageSize, InboundReviewQueries q, CancellationToken ct) =>
                TypedResults.Ok(await q.ListAsync(new ListInboundMessagesQuery(QueryParsing.ParseEnum<InboundMessageStatus>(status, StatusParameter),
                    new PageRequest(page ?? PageRequest.FirstPage, pageSize ?? PageRequest.DefaultPageSize)), ct)))
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);
        messages.MapGet(IdRoute, async (Guid id, InboundReviewQueries q, CancellationToken ct) => TypedResults.Ok(await q.GetAsync(id, ct)))
            .ProducesProblem(StatusCodes.Status404NotFound);
        Action(messages.MapPost($"{IdRoute}/attach", async (Guid id, AttachInboundMessageRequest r, AttachInboundMessageHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new AttachInboundMessageCommand(id, r.TicketNumber, r.Version), ct))));
        Action(messages.MapPost($"{IdRoute}/discard", async (Guid id, DiscardInboundMessageRequest r, DiscardInboundMessageHandler h, CancellationToken ct) =>
            TypedResults.Ok(await h.HandleAsync(new DiscardInboundMessageCommand(id, r.Note, r.Version), ct))));
        return messages;
    }

    private static void Action(RouteHandlerBuilder route) =>
        route.ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
}
