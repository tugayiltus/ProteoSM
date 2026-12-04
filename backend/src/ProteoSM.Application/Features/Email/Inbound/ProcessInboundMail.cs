using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Application.Sla;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Email;
using ProteoSM.Domain.Notifications;
using ProteoSM.Domain.Tickets;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Email.Inbound;

/// <summary>
/// Files one message from the shared mailbox (ADR-0056): a reply from the requester of an open ticket becomes their public
/// comment; anything else goes to the review queue, and auto replies are dropped. A message whose key is already stored
/// is a repeat delivery and changes nothing, so the mailbox can mark it seen again after a crash.
/// </summary>
public sealed class ProcessInboundMailHandler(IAppDbContext db, INotificationOutbox outbox, SlaTracker sla, TimeProvider clock)
{
    private sealed record Sender(Guid Id, UserRole Role);

    /// <summary>The stored status, or null for a repeat delivery.</summary>
    public async Task<InboundMessageStatus?> HandleAsync(InboundMail mail, CancellationToken cancellationToken)
    {
        var key = InboundMailRules.MessageKey(mail.MessageId, mail.UidValidity, mail.Uid);
        if (await db.InboundMessages.AnyAsync(m => m.Key == key, cancellationToken))
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var header = new InboundMessageHeader(key, mail.FromAddress, mail.FromName, mail.Subject, mail.Date ?? now);
        var sender = await FindSenderAsync(mail.FromAddress, cancellationToken);
        InboundMessage message;
        if (mail.IsTooLarge)
        {
            message = InboundMessage.Receive(header, null, null, mail.AttachmentCount, now).ToReview(InboundReviewReason.TooLarge, sender?.Id, null);
        }
        else
        {
            var text = mail.TextBody ?? (mail.HtmlBody is null ? string.Empty : InboundMailRules.HtmlToText(mail.HtmlBody));
            message = InboundMessage.Receive(header, InboundMailRules.CutQuoted(text), text, mail.AttachmentCount, now);
            if (InboundMailRules.IsAutoReply(mail.Headers, mail.FromAddress))
            {
                message.Drop();
            }
            else
            {
                await FileAsync(message, mail, sender, now, cancellationToken);
            }
        }

        db.InboundMessages.Add(message);
        try
        {
            await db.RunInTransactionAsync(async ct =>
            {
                await db.SaveChangesAsync(ct);
                if (message is { Status: InboundMessageStatus.Applied, TicketId: { } ticketId })
                {
                    await TicketActivity.TouchAsync(db, ticketId, now, ct);
                }
            }, cancellationToken);
        }
        catch (DomainException exception) when (exception.Code == ErrorCodes.Duplicate)
        {
            // Another reader stored the same message first.
            db.ClearTracked();
            return null;
        }

        return message.Status;
    }

    private async Task FileAsync(InboundMessage message, InboundMail mail, Sender? sender, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (sender is null)
        {
            message.ToReview(InboundReviewReason.UnknownSender, null, null);
            return;
        }

        if (InboundMailRules.IsSuspicious(mail.Headers))
        {
            message.ToReview(InboundReviewReason.Suspicious, sender.Id, null);
            return;
        }

        var (ticket, verified) = await FindTicketAsync(mail, sender.Id, cancellationToken);
        if (ticket is null)
        {
            message.ToReview(InboundReviewReason.NoTicket, sender.Id, null);
        }
        else if (ticket.RequesterId != sender.Id)
        {
            message.ToReview(InboundReviewReason.NotRequester, sender.Id, ticket.Id);
        }
        else if (ticket.Status is TicketStatus.Completed or TicketStatus.Cancelled)
        {
            message.ToReview(InboundReviewReason.TicketClosed, sender.Id, ticket.Id);
        }
        else if (!verified)
        {
            message.ToReview(InboundReviewReason.NotVerified, sender.Id, ticket.Id);
        }
        else if (string.IsNullOrEmpty(message.Body))
        {
            message.ToReview(InboundReviewReason.EmptyBody, sender.Id, ticket.Id);
        }
        else
        {
            var comment = TicketComment.Create(ticket.Id, sender.Id, message.Body, Visibility.Public, now);
            db.TicketComments.Add(comment);
            TicketTimeline.Record(db, ticket, TicketEventKind.PublicComment, Visibility.Public, sender.Id, now, new { commentId = comment.Id, files = 0 });
            outbox.Add(NotificationEventTypes.PublicReply, ticket.Id, sender.Id);
            await sla.OnPublicReplyAsync(ticket, sender.Id, sender.Role, cancellationToken);
            message.Apply(sender.Id, ticket.Id, comment.Id);
        }
    }

    private async Task<Sender?> FindSenderAsync(string fromAddress, CancellationToken cancellationToken)
    {
        var normalized = User.NormalizeEmail(fromAddress);
        return await db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized && u.IsActive)
            .Select(u => new Sender(u.Id, u.Role))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// A reply to an outgoing mail sent to the sender is verified: only that user received its Message-ID. The ticket
    /// number in the subject alone finds the ticket but proves nothing, because anyone can write it.
    /// </summary>
    private async Task<(Ticket? Ticket, bool Verified)> FindTicketAsync(InboundMail mail, Guid senderId, CancellationToken cancellationToken)
    {
        var deliveryIds = OutgoingMessageId.ParseAll(mail.InReplyTo).Concat(OutgoingMessageId.ParseAll(mail.References)).Distinct().ToList();
        if (deliveryIds.Count > 0)
        {
            var ticketId = await db.EmailDeliveries.AsNoTracking()
                .Where(d => deliveryIds.Contains(d.Id) && d.RecipientUserId == senderId)
                .Join(db.OutboxEvents, d => d.OutboxId, o => o.Id, (_, o) => o.TicketId)
                .FirstOrDefaultAsync(id => id != null, cancellationToken);
            if (ticketId is not null)
            {
                return (await db.Tickets.SingleAsync(t => t.Id == ticketId, cancellationToken), true);
            }
        }

        return InboundMailRules.FindTicketNumber(mail.Subject) is { } number
            ? (await db.Tickets.SingleOrDefaultAsync(t => t.Number == number, cancellationToken), false)
            : (null, false);
    }
}
