using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProteoSM.Application.Abstractions;

namespace ProteoSM.Application.Features.Email.Inbound;

/// <summary>
/// One run of the inbound mail reader (ADR-0056): does nothing while the settings are off, else files at most
/// <c>batch</c> unseen messages. A failure (server down, wrong password) throws, so the job heartbeat shows it; no
/// message is lost, because a message is marked seen only after its row is saved.
/// </summary>
public sealed class ReadInboundMailHandler(
    IAppDbContext db, InboundMailConnectionFactory connections, IInboundMailbox mailbox, ProcessInboundMailHandler process, ILogger<ReadInboundMailHandler> logger)
{
    public const string UnreadablePasswordMessage = "The stored mailbox password cannot be read.";

    public async Task<int> HandleAsync(int batch, CancellationToken cancellationToken)
    {
        var settings = await db.InboundMailSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!settings.IsEnabled)
        {
            return 0;
        }

        var connection = connections.Create(settings) ?? throw new InvalidOperationException(UnreadablePasswordMessage);
        var read = await mailbox.ReadAsync(connection, batch, async (mail, ct) =>
        {
            try
            {
                var status = await process.HandleAsync(mail, ct);
                logger.LogInformation("Inbound message {Uid} filed as {Status}.", mail.Uid, status?.ToString() ?? "duplicate");
            }
            finally
            {
                // Each message is its own unit: nothing tracked for one message may leak into the next save.
                db.ClearTracked();
            }
        }, cancellationToken);
        return read;
    }
}
