using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Application.Common.Paging;
using ProteoSM.Application.Features.Tickets;
using ProteoSM.Domain.Audit;
using ProteoSM.Domain.Email;
using ProteoSM.Domain.Tickets;
using ProteoSM.Domain.Users;

namespace ProteoSM.Application.Features.Email.Inbound;

public sealed record InboundMessageItem(
    Guid Id,
    string FromAddress,
    string? FromName,
    string Subject,
    DateTimeOffset ReceivedAt,
    InboundMessageStatus Status,
    InboundReviewReason? Reason,
    string? TicketNumber,
    int AttachmentCount);

/// <summary><see cref="OriginalText"/> is the full text with quoted history: staff see it here, employees never do.</summary>
public sealed record InboundMessageDetail(
    Guid Id,
    string FromAddress,
    string? FromName,
    string? SenderName,
    string Subject,
    DateTimeOffset ReceivedAt,
    InboundMessageStatus Status,
    InboundReviewReason? Reason,
    string? TicketNumber,
    string? Body,
    string? OriginalText,
    int AttachmentCount,
    string? HandledByName,
    DateTimeOffset? HandledAt,
    string? DiscardNote,
    uint Version);

public sealed record ListInboundMessagesQuery(InboundMessageStatus? Status, PageRequest Paging);

public sealed record AttachInboundMessageCommand(Guid Id, string TicketNumber, uint Version);

public sealed record DiscardInboundMessageCommand(Guid Id, string Note, uint Version);

/// <summary>
/// The note "Kayda ekle" writes. Its Turkish text is product content (like the test email text), so it lives here and not
/// in the locale files.
/// </summary>
public static class InboundNoteText
{
    public static string For(InboundMessage message)
    {
        var from = message.FromName is null ? message.FromAddress : $"{message.FromName} <{message.FromAddress}>";
        var note = $"E-posta ile geldi.\nGönderen: {from}\nKonu: {message.Subject}\n\n{message.Body ?? message.OriginalText}";
        return note.Length <= TicketComment.BodyMaxLength ? note : note[..TicketComment.BodyMaxLength];
    }
}

internal sealed class AttachInboundMessageValidator : AbstractValidator<AttachInboundMessageCommand>
{
    public AttachInboundMessageValidator() => RuleFor(c => c.TicketNumber).NotEmpty().Must(TicketNumber.IsValid);
}

internal sealed class DiscardInboundMessageValidator : AbstractValidator<DiscardInboundMessageCommand>
{
    public DiscardInboundMessageValidator() => RuleFor(c => c.Note).NotEmpty().MaximumLength(InboundMessage.DiscardNoteMaxLength);
}

/// <summary>Admins and members of the default intake team work the review queue (owner decision); others get not found.</summary>
public sealed class InboundReviewAccess(IAppDbContext db, ICurrentActor actor)
{
    public async Task<bool> CanReviewAsync(CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId)
        {
            return false;
        }

        var role = await db.Users.Where(u => u.Id == userId).Select(u => u.Role).SingleAsync(cancellationToken);
        return role == UserRole.Admin
            || await db.TeamMemberships.AnyAsync(m => m.UserId == userId && db.Teams.Any(t => t.Id == m.TeamId && t.IsDefaultIntake), cancellationToken);
    }

    public async Task<Guid> RequireAsync(CancellationToken cancellationToken) =>
        await CanReviewAsync(cancellationToken) ? actor.UserId!.Value : throw new NotFoundException(AuditEntityTypes.InboundMessage);
}

public sealed class InboundReviewQueries(IAppDbContext db, InboundReviewAccess access)
{
    /// <summary>Waiting messages by default; dropped messages are only counted, never listed.</summary>
    public async Task<PagedResult<InboundMessageItem>> ListAsync(ListInboundMessagesQuery query, CancellationToken cancellationToken)
    {
        await access.RequireAsync(cancellationToken);
        var status = query.Status ?? InboundMessageStatus.Review;
        var page = query.Paging.NormalizedPage;
        var size = query.Paging.NormalizedPageSize;
        var rows = db.InboundMessages.AsNoTracking().Where(m => m.Status == status && m.Status != InboundMessageStatus.Dropped);
        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(m => m.ReceivedAt)
            .ThenByDescending(m => m.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(m => new InboundMessageItem(m.Id, m.FromAddress, m.FromName, m.Subject, m.ReceivedAt, m.Status, m.Reason,
                db.Tickets.Where(t => t.Id == m.TicketId).Select(t => t.Number).FirstOrDefault(), m.AttachmentCount))
            .ToListAsync(cancellationToken);
        return new PagedResult<InboundMessageItem>(items, page, size, total);
    }

    public async Task<InboundMessageDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await access.RequireAsync(cancellationToken);
        return await db.InboundMessages.AsNoTracking()
            .Where(m => m.Id == id && m.Status != InboundMessageStatus.Dropped)
            .Select(m => new InboundMessageDetail(m.Id, m.FromAddress, m.FromName,
                db.Users.Where(u => u.Id == m.SenderUserId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault(),
                m.Subject, m.ReceivedAt, m.Status, m.Reason,
                db.Tickets.Where(t => t.Id == m.TicketId).Select(t => t.Number).FirstOrDefault(),
                m.Body, m.OriginalText, m.AttachmentCount,
                db.Users.Where(u => u.Id == m.HandledById).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault(),
                m.HandledAt, m.DiscardNote, m.Version))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.InboundMessage);
    }
}

/// <summary>
/// "Kayda ekle": adds the message as an internal note by the acting staff member, never as a public comment, because the
/// sender was not matched as the requester. The staff member must be able to work the ticket.
/// </summary>
public sealed class AttachInboundMessageHandler(
    IAppDbContext db, InboundReviewAccess access, TicketScope scope, IValidator<AttachInboundMessageCommand> validator, IAuditLog audit, InboundReviewQueries queries, TimeProvider clock)
{
    public async Task<InboundMessageDetail> HandleAsync(AttachInboundMessageCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var staffId = await access.RequireAsync(cancellationToken);
        var message = await db.InboundMessages.SingleOrDefaultAsync(m => m.Id == command.Id && m.Status != InboundMessageStatus.Dropped, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.InboundMessage);
        db.SetExpectedVersion(message, command.Version);
        var (ticket, _) = await scope.LoadForWorkAsync(command.TicketNumber, cancellationToken);
        var now = clock.GetUtcNow();
        var comment = TicketComment.Create(ticket.Id, staffId, InboundNoteText.For(message), Visibility.Internal, now);
        message.AttachTo(ticket.Id, comment.Id, staffId, now);
        db.TicketComments.Add(comment);
        TicketTimeline.Record(db, ticket, TicketEventKind.InternalNote, Visibility.Internal, staffId, now, new { commentId = comment.Id, files = 0 });
        audit.Record(AuditActions.InboundMessageAttached, AuditEntityTypes.InboundMessage, message.Id, newValues: new { ticket.Number, CommentId = comment.Id });
        await db.RunInTransactionAsync(async ct =>
        {
            await db.SaveChangesAsync(ct);
            await TicketActivity.TouchAsync(db, ticket.Id, now, ct);
        }, cancellationToken);
        return await queries.GetAsync(message.Id, cancellationToken);
    }
}

public sealed class DiscardInboundMessageHandler(
    IAppDbContext db, InboundReviewAccess access, IValidator<DiscardInboundMessageCommand> validator, IAuditLog audit, InboundReviewQueries queries, TimeProvider clock)
{
    public async Task<InboundMessageDetail> HandleAsync(DiscardInboundMessageCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        var staffId = await access.RequireAsync(cancellationToken);
        var message = await db.InboundMessages.SingleOrDefaultAsync(m => m.Id == command.Id && m.Status != InboundMessageStatus.Dropped, cancellationToken)
            ?? throw new NotFoundException(AuditEntityTypes.InboundMessage);
        db.SetExpectedVersion(message, command.Version);
        message.Discard(command.Note, staffId, clock.GetUtcNow());
        audit.Record(AuditActions.InboundMessageDiscarded, AuditEntityTypes.InboundMessage, message.Id, newValues: new { message.DiscardNote });
        await db.SaveChangesAsync(cancellationToken);
        return await queries.GetAsync(message.Id, cancellationToken);
    }
}
