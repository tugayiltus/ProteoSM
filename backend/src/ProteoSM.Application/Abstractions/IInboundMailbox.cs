using ProteoSM.Domain.Email;

namespace ProteoSM.Application.Abstractions;

/// <summary>
/// The shared mailbox to read, with the password in plain text for this call only. <see cref="ToString"/> prints only the
/// host and port, so a log or exception message never shows the password.
/// </summary>
public sealed record ImapConnection(string Host, int Port, EmailSecurity Security, string UserName, string Password, string Folder)
{
    public override string ToString() => $"{Host}:{Port}";
}

/// <summary>
/// One message read from the mailbox. <see cref="Headers"/> has case-insensitive names; a repeated header has its values
/// joined by a line break. <see cref="IsTooLarge"/> messages carry no body.
/// </summary>
public sealed record InboundMail(
    string? MessageId,
    uint UidValidity,
    uint Uid,
    string FromAddress,
    string? FromName,
    string Subject,
    DateTimeOffset? Date,
    IReadOnlyDictionary<string, string> Headers,
    string? TextBody,
    string? HtmlBody,
    int AttachmentCount,
    bool IsTooLarge,
    string? InReplyTo,
    string? References);

/// <summary>The IMAP mailbox the Worker reads (ADR-0056).</summary>
public interface IInboundMailbox
{
    /// <summary>Connects, logs in and opens the folder. It returns a failure as an <c>inbound_mail.*</c> code and never throws for it.</summary>
    Task<EmailTestResult> TestAsync(ImapConnection connection, CancellationToken cancellationToken);

    /// <summary>
    /// Hands at most <paramref name="maxMessages"/> unseen messages to <paramref name="handle"/>, oldest first, and marks
    /// each one seen only after <paramref name="handle"/> returns. A message whose handling throws stays unseen, the rest
    /// still run, and the call then throws. Returns the number of messages marked seen.
    /// </summary>
    Task<int> ReadAsync(ImapConnection connection, int maxMessages, Func<InboundMail, CancellationToken, Task> handle, CancellationToken cancellationToken);
}
