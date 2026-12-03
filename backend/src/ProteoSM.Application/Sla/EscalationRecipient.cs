using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Domain.Notifications;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Application.Sla;

/// <summary>Who gets one <c>sla_escalated</c> email, or why nobody does (ADR-0051).</summary>
public sealed record EscalationResolution(Recipient? Recipient, string? SkipReason);

/// <summary>
/// Resolves the escalation contact at dispatch time from current data: the ticket team's contact, else the global
/// one. A contact who cannot get the mail still gets an internal timeline event with the reason, so the team sees
/// that the escalation did not reach anyone.
/// </summary>
public static class EscalationRecipient
{
    public const string NoContact = "no_contact";
    public const string ContactInactive = "contact_inactive";
    public const string ContactNoAccess = "contact_no_access";

    /// <summary>Key of the outbox event id in the timeline event data (camel case, as serialized).</summary>
    public const string OutboxEventIdKey = "outboxEventId";

    public static async Task<EscalationResolution> ResolveAsync(IAppDbContext db, OutboxEvent outboxEvent, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ticket = await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == outboxEvent.TicketId, cancellationToken);
        var contactId = await db.Teams.Where(t => t.Id == ticket.TeamId).Select(t => t.EscalationUserId).SingleOrDefaultAsync(cancellationToken)
            ?? await db.SystemSettings.Select(s => s.EscalationUserId).SingleOrDefaultAsync(cancellationToken);
        if (contactId is not { } userId)
        {
            // Nothing was configured, so nothing was promised: no timeline event.
            return new EscalationResolution(null, NoContact);
        }

        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, cancellationToken);
        var name = $"{user.FirstName} {user.LastName}";
        string? reason = null;
        if (!user.IsActive)
        {
            reason = ContactInactive;
        }
        else
        {
            var teamIds = await db.TeamMemberships.Where(m => m.UserId == userId).Select(m => m.TeamId).ToListAsync(cancellationToken);
            if (!new TicketViewer(userId, user.Role, teamIds).CanWork(ticket))
            {
                reason = ContactNoAccess;
            }
        }

        TicketTimeline.Record(db, ticket, TicketEventKind.SlaEscalated, Visibility.Internal, actorUserId: null, now, new
        {
            Metric = MetricOf(outboxEvent),
            RecipientName = name,
            Reason = reason,
            OutboxEventId = outboxEvent.Id,
        });
        return reason is null ? new EscalationResolution(new Recipient(user.Id, user.Email, name), null) : new EscalationResolution(null, reason);
    }

    private static string? MetricOf(OutboxEvent outboxEvent)
    {
        using var payload = JsonDocument.Parse(outboxEvent.Payload);
        return payload.RootElement.TryGetProperty(OutboxEvent.SlaMetricKey, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }
}
