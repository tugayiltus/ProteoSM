using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Features.Operations;

namespace ProteoSM.Worker.Jobs;

/// <summary>Runs <see cref="NotifyBackupProblemsHandler"/> on an interval: a failed or silent backup mails the admins once per run (ADR-0057).</summary>
public sealed class BackupMonitorJob(
    IServiceScopeFactory scopes,
    IOptionsMonitor<WorkerOptions> options,
    TimeProvider clock,
    ILogger<BackupMonitorJob> logger)
    : PeriodicJob(scopes, options, clock, logger)
{
    public const string JobName = "BackupMonitor";

    protected override string Name => JobName;

    protected override Task RunOnceAsync(IServiceProvider scoped, CancellationToken cancellationToken) =>
        scoped.GetRequiredService<NotifyBackupProblemsHandler>().HandleAsync(cancellationToken);
}
