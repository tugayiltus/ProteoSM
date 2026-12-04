using ProteoSM.Domain.Common;
using ProteoSM.Domain.Email;

namespace ProteoSM.Domain.Tests.Email;

public sealed class InboundMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Staff = Guid.CreateVersion7();
    private static readonly Guid TicketId = Guid.CreateVersion7();

    private static InboundMessage Review() => InboundMessage.Receive(
        new InboundMessageHeader("k-1", "x@disari.com", "X", "Re: yardım", Now),
        "Yardım", "Yardım\n> eski", 0, Now).ToReview(InboundReviewReason.UnknownSender, senderId: null, ticketId: null);

    [Fact]
    public void Received_text_is_clipped_to_its_limits()
    {
        var message = InboundMessage.Receive(
            new InboundMessageHeader("k-1", "x@disari.com", new string('n', 500), new string('s', 900), Now),
            new string('b', 9000), new string('o', InboundMessage.OriginalMaxLength + 10), 2, Now);

        Assert.Equal(InboundMessage.SubjectMaxLength, message.Subject.Length);
        Assert.Equal(InboundMessage.FromNameMaxLength, message.FromName!.Length);
        Assert.Equal(InboundMessage.BodyMaxLength, message.Body!.Length);
        Assert.Equal(InboundMessage.OriginalMaxLength, message.OriginalText!.Length);
        Assert.Equal(2, message.AttachmentCount);
    }

    [Fact]
    public void Applied_message_keeps_ticket_and_comment()
    {
        var commentId = Guid.CreateVersion7();
        var sender = Guid.CreateVersion7();

        var message = InboundMessage.Receive(new InboundMessageHeader("k-1", "a@sirket.com", null, "Re", Now), "Tamam", "Tamam", 0, Now)
            .Apply(sender, TicketId, commentId);

        Assert.Equal(InboundMessageStatus.Applied, message.Status);
        Assert.Equal((sender, TicketId, commentId), (message.SenderUserId, message.TicketId, message.CommentId));
        Assert.Null(message.Reason);
    }

    [Fact]
    public void Review_message_can_be_attached_once()
    {
        var message = Review();
        var commentId = Guid.CreateVersion7();

        message.AttachTo(TicketId, commentId, Staff, Now);

        Assert.Equal(InboundMessageStatus.Attached, message.Status);
        Assert.Equal((TicketId, commentId, Staff, Now), (message.TicketId!.Value, message.CommentId!.Value, message.HandledById!.Value, message.HandledAt!.Value));
        var again = Assert.Throws<DomainException>(() => message.AttachTo(TicketId, commentId, Staff, Now));
        Assert.Equal(ErrorCodes.InboundMessageHandled, again.Code);
    }

    [Fact]
    public void Review_message_can_be_discarded_with_a_note()
    {
        var message = Review();

        message.Discard("  Reklam  ", Staff, Now);

        Assert.Equal(InboundMessageStatus.Discarded, message.Status);
        Assert.Equal("Reklam", message.DiscardNote);
        Assert.Throws<DomainException>(() => message.Discard("Reklam", Staff, Now));
    }

    [Fact]
    public void Dropped_message_is_not_in_review()
    {
        var message = InboundMessage.Receive(new InboundMessageHeader("k-1", "postmaster@x.com", null, "Undelivered", Now), null, null, 0, Now).Drop();

        Assert.Equal(InboundMessageStatus.Dropped, message.Status);
        Assert.Equal(InboundReviewReason.AutoReply, message.Reason);
        Assert.Throws<DomainException>(() => message.AttachTo(TicketId, Guid.CreateVersion7(), Staff, Now));
    }
}
