using ProteoSM.Domain.Common;
using ProteoSM.Domain.Tickets;
using ProteoSM.Domain.Users;

namespace ProteoSM.Domain.Email;

/// <summary>What happened to one message read from the shared mailbox (ADR-0056).</summary>
public enum InboundMessageStatus
{
    /// <summary>Added to its ticket as the requester's public comment.</summary>
    Applied,

    /// <summary>Waiting in the review queue.</summary>
    Review,

    /// <summary>An auto reply or a bounce: counted, never shown in the queue.</summary>
    Dropped,

    /// <summary>A staff member added it to a ticket from the review queue.</summary>
    Attached,

    /// <summary>A staff member discarded it from the review queue.</summary>
    Discarded,
}

/// <summary>Why a message went to the review queue, or was dropped.</summary>
public enum InboundReviewReason
{
    UnknownSender,
    NoTicket,
    NotRequester,
    TicketClosed,
    Suspicious,
    EmptyBody,
    TooLarge,
    AutoReply,

    /// <summary>
    /// The ticket was found only by the number in the subject. A From address is easy to forge, so only a reply to an
    /// outgoing mail sent to that user proves the sender (ADR-0056).
    /// </summary>
    NotVerified,
}

/// <summary>The envelope values of a message. <paramref name="Key"/> is the duplicate key from <see cref="InboundMailRules.MessageKey"/>.</summary>
public sealed record InboundMessageHeader(string Key, string FromAddress, string? FromName, string Subject, DateTimeOffset ReceivedAt);

/// <summary>
/// One message read from the shared mailbox. The unique <see cref="Key"/> makes a second delivery of the same message a
/// no-op. <see cref="Body"/> is the text without quoted history; <see cref="OriginalText"/> keeps the full text for review
/// and is never shown to employees.
/// </summary>
public sealed class InboundMessage : Entity
{
    public const int KeyMaxLength = 500;
    public const int FromAddressMaxLength = User.EmailMaxLength;
    public const int FromNameMaxLength = 200;
    public const int SubjectMaxLength = 300;
    public const int BodyMaxLength = TicketComment.BodyMaxLength;
    public const int OriginalMaxLength = 100_000;
    public const int DiscardNoteMaxLength = 500;

    public string Key { get; private init; } = string.Empty;
    public string FromAddress { get; private init; } = string.Empty;
    public string? FromName { get; private init; }
    public string Subject { get; private init; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; private init; }
    public string? Body { get; private init; }
    public string? OriginalText { get; private init; }
    public int AttachmentCount { get; private init; }
    public InboundMessageStatus Status { get; private set; } = InboundMessageStatus.Review;
    public InboundReviewReason? Reason { get; private set; }
    public Guid? SenderUserId { get; private set; }
    public Guid? TicketId { get; private set; }
    public Guid? CommentId { get; private set; }
    public Guid? HandledById { get; private set; }
    public DateTimeOffset? HandledAt { get; private set; }
    public string? DiscardNote { get; private set; }
    public DateTimeOffset CreatedAt { get; private init; }

    public static InboundMessage Receive(InboundMessageHeader header, string? body, string? originalText, int attachmentCount, DateTimeOffset now) => new()
    {
        Key = header.Key,
        FromAddress = Clip(header.FromAddress.Trim(), FromAddressMaxLength)!,
        FromName = Clip(string.IsNullOrWhiteSpace(header.FromName) ? null : header.FromName.Trim(), FromNameMaxLength),
        Subject = Clip(header.Subject, SubjectMaxLength)!,
        ReceivedAt = header.ReceivedAt,
        Body = Clip(body, BodyMaxLength),
        OriginalText = Clip(originalText, OriginalMaxLength),
        AttachmentCount = attachmentCount,
        CreatedAt = now,
    };

    public InboundMessage Apply(Guid senderId, Guid ticketId, Guid commentId)
    {
        Status = InboundMessageStatus.Applied;
        Reason = null;
        SenderUserId = senderId;
        TicketId = ticketId;
        CommentId = commentId;
        return this;
    }

    public InboundMessage ToReview(InboundReviewReason reason, Guid? senderId, Guid? ticketId)
    {
        Status = InboundMessageStatus.Review;
        Reason = reason;
        SenderUserId = senderId;
        TicketId = ticketId;
        return this;
    }

    public InboundMessage Drop()
    {
        Status = InboundMessageStatus.Dropped;
        Reason = InboundReviewReason.AutoReply;
        return this;
    }

    public void AttachTo(Guid ticketId, Guid commentId, Guid staffId, DateTimeOffset now)
    {
        RequireReview();
        Status = InboundMessageStatus.Attached;
        TicketId = ticketId;
        CommentId = commentId;
        HandledById = staffId;
        HandledAt = now;
    }

    public void Discard(string note, Guid staffId, DateTimeOffset now)
    {
        RequireReview();
        Status = InboundMessageStatus.Discarded;
        DiscardNote = Clip(note.Trim(), DiscardNoteMaxLength);
        HandledById = staffId;
        HandledAt = now;
    }

    private void RequireReview()
    {
        if (Status != InboundMessageStatus.Review)
        {
            throw new DomainException(ErrorCodes.InboundMessageHandled, "The message is not waiting for review.");
        }
    }

    private static string? Clip(string? value, int maxLength) => value is null || value.Length <= maxLength ? value : value[..maxLength];
}
