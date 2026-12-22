using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Common;
using ProteoSM.Domain.Email;
using ProteoSM.Infrastructure.Net;

namespace ProteoSM.Infrastructure.Email;

/// <summary>
/// Reads the shared mailbox over IMAP with MailKit (ADR-0056). The host passes <see cref="OutboundTargetPolicy"/> like an
/// SMTP host. Messages are fetched with <c>BODY.PEEK</c>, so only <see cref="IInboundMailbox.ReadAsync"/> marks them seen,
/// after the caller saved them.
/// </summary>
internal sealed class ImapInboundMailbox(ILogger<ImapInboundMailbox> logger) : IInboundMailbox
{
    /// <summary>One deadline for a whole test, and for each step of a read.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>A larger message is not downloaded: it goes to review with its envelope only.</summary>
    public const uint MaxMessageBytes = 1_048_576;

    public async Task<EmailTestResult> TestAsync(ImapConnection connection, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Timeout);
        try
        {
            using var client = await ConnectAsync(connection, deadline.Token);
            var folder = await OpenFolderAsync(client, connection.Folder, FolderAccess.ReadOnly, deadline.Token);
            await folder.CloseAsync(false, deadline.Token);
            await client.DisconnectAsync(true, deadline.Token);
            return new EmailTestResult(true, null, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new EmailTestResult(false, ErrorCodes.InboundMailTimeout, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new EmailTestResult(false, CodeOf(exception), Detail(exception, connection));
        }
    }

    public async Task<int> ReadAsync(ImapConnection connection, int maxMessages, Func<InboundMail, CancellationToken, Task> handle, CancellationToken cancellationToken)
    {
        using var client = await ConnectAsync(connection, cancellationToken);
        var folder = await OpenFolderAsync(client, connection.Folder, FolderAccess.ReadWrite, cancellationToken);
        var unseen = await folder.SearchAsync(SearchQuery.NotSeen, cancellationToken);
        var batch = unseen.OrderBy(uid => uid.Id).Take(maxMessages).ToList();
        var marked = 0;
        var failed = 0;
        if (batch.Count > 0)
        {
            var summaries = await folder.FetchAsync(batch, MessageSummaryItems.UniqueId | MessageSummaryItems.Size | MessageSummaryItems.Envelope, cancellationToken);
            foreach (var summary in summaries.OrderBy(s => s.UniqueId.Id))
            {
                try
                {
                    var mail = summary.Size > MaxMessageBytes
                        ? FromEnvelope(summary, folder.UidValidity)
                        : FromMessage(await folder.GetMessageAsync(summary.UniqueId, cancellationToken), summary.UniqueId, folder.UidValidity);
                    await handle(mail, cancellationToken);
                    await folder.AddFlagsAsync(summary.UniqueId, MessageFlags.Seen, true, cancellationToken);
                    marked++;
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // The message stays unseen and is tried again on the next run; the others still go through.
                    failed++;
                    logger.LogError(exception, "Inbound message {Uid} could not be filed.", summary.UniqueId.Id);
                }
            }
        }

        await client.DisconnectAsync(true, cancellationToken);
        return failed == 0 ? marked : throw new InvalidOperationException($"{failed} inbound message(s) could not be filed; they stay unseen.");
    }

    private static async Task<ImapClient> ConnectAsync(ImapConnection connection, CancellationToken cancellationToken)
    {
        var client = new ImapClient { Timeout = (int)Timeout.TotalMilliseconds };
        try
        {
            var socket = await OutboundTargetPolicy.ConnectAsync(connection.Host, connection.Port, OutboundTargetPolicy.IsAllowed, cancellationToken);
            var options = connection.Security == EmailSecurity.StartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.SslOnConnect;
            // The host name still goes to MailKit for the TLS certificate check.
            await client.ConnectAsync(socket, connection.Host, connection.Port, options, cancellationToken);
            await client.AuthenticateAsync(connection.UserName, connection.Password, cancellationToken);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static async Task<IMailFolder> OpenFolderAsync(ImapClient client, string name, FolderAccess access, CancellationToken cancellationToken)
    {
        var folder = name.Equals(InboundMailSettings.DefaultFolder, StringComparison.OrdinalIgnoreCase) ? client.Inbox : await client.GetFolderAsync(name, cancellationToken);
        await folder.OpenAsync(access, cancellationToken);
        return folder;
    }

    private static InboundMail FromMessage(MimeMessage message, UniqueId uid, uint uidValidity)
    {
        var from = message.From.Mailboxes.FirstOrDefault();
        var headers = message.Headers
            .GroupBy(h => h.Field, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => string.Join('\n', g.Select(h => h.Value)), StringComparer.OrdinalIgnoreCase);
        return new InboundMail(
            message.MessageId,
            uidValidity,
            uid.Id,
            from?.Address ?? string.Empty,
            from?.Name,
            message.Subject ?? string.Empty,
            message.Date == DateTimeOffset.MinValue ? null : message.Date,
            headers,
            message.TextBody,
            message.HtmlBody,
            message.Attachments.Count(),
            IsTooLarge: false,
            message.InReplyTo,
            string.Join(' ', message.References));
    }

    private static InboundMail FromEnvelope(IMessageSummary summary, uint uidValidity)
    {
        var envelope = summary.Envelope;
        var from = envelope?.From.Mailboxes.FirstOrDefault();
        return new InboundMail(
            envelope?.MessageId,
            uidValidity,
            summary.UniqueId.Id,
            from?.Address ?? string.Empty,
            from?.Name,
            envelope?.Subject ?? string.Empty,
            envelope?.Date,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            TextBody: null,
            HtmlBody: null,
            AttachmentCount: 0,
            IsTooLarge: true,
            envelope?.InReplyTo,
            References: null);
    }

    private static string CodeOf(Exception exception) => exception switch
    {
        OutboundTargetRefusedException => ErrorCodes.InboundMailHostNotAllowed,
        AuthenticationException => ErrorCodes.InboundMailAuthFailed,
        FolderNotFoundException => ErrorCodes.InboundMailFolderNotFound,
        TimeoutException => ErrorCodes.InboundMailTimeout,
        _ => ErrorCodes.InboundMailConnectFailed,
    };

    private static string Detail(Exception exception, ImapConnection connection)
    {
        var detail = SecretRedactor.Redact(ErrorSanitizer.Sanitize(exception, int.MaxValue), connection.UserName, connection.Password);
        return detail.Length > EmailSettings.TestDetailMaxLength ? detail[..EmailSettings.TestDetailMaxLength] : detail;
    }
}
