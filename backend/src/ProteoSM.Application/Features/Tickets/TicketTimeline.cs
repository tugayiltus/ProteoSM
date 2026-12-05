using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Features.Tickets;

/// <summary>Adds timeline rows in the same unit of work as the change.</summary>
internal static class TicketTimeline
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public static void Record(IAppDbContext db, Ticket ticket, TicketEventKind kind, Visibility visibility, Guid? actorUserId, DateTimeOffset now, object? data = null) =>
        db.TicketEvents.Add(TicketEvent.Record(ticket.Id, kind, visibility, actorUserId, JsonSerializer.Serialize(data ?? new { }, Json), now));
}

/// <summary>
/// Marks activity (comment, link) without the ticket's concurrency check: these actions carry no version, so a
/// status change at the same moment must not make them fail. The update still changes the row's <c>xmin</c>, so a
/// versioned action sent afterwards from an older screen gets a conflict and reloads. This is intended.
/// </summary>
internal static class TicketActivity
{
    public static Task TouchAsync(IAppDbContext db, Guid ticketId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Tickets.Where(t => t.Id == ticketId).ExecuteUpdateAsync(set => set.SetProperty(t => t.UpdatedAt, now), cancellationToken);
}
