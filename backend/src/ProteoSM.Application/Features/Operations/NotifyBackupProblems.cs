using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Domain.Notifications;
using ProteoSM.Domain.Operations;

namespace ProteoSM.Application.Features.Operations;

/// <summary>
/// Writes one <c>backup_failed</c> event per backup job and run when the job's newest run failed or the job stopped
/// reporting (older than its stale limit). The backup container reports into <c>worker_heartbeats</c>; the run already
/// announced is kept in <see cref="WorkerHeartbeat.AlertedRunAt"/> (ADR-0057). Returns the number of events written.
/// </summary>
public sealed class NotifyBackupProblemsHandler(IAppDbContext db, INotificationOutbox outbox, IOptionsMonitor<WorkerJobsOptions> options, TimeProvider clock)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var configured = options.CurrentValue;
        var heartbeats = await db.WorkerHeartbeats
            .Where(h => BackupJobs.All.Contains(h.Job))
            .ToListAsync(cancellationToken);

        var written = 0;
        foreach (var newest in heartbeats.GroupBy(h => h.Job).Select(g => g.MaxBy(h => h.LastRunAt)!))
        {
            var stale = now - newest.LastRunAt > configured.StaleLimitOf(newest.Job);
            if ((newest.LastError is null && !stale) || !newest.MarkAlerted())
            {
                continue;
            }

            outbox.AddForSubject(NotificationEventTypes.BackupFailed, OutboxSubjectTypes.Backup, newest.Id, userId: null);
            written++;
        }

        await db.SaveChangesAsync(cancellationToken);
        return written;
    }
}
