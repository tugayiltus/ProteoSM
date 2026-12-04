using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Features.Email.Inbound;

namespace ProteoSM.Worker.Jobs;

/// <summary>Runs <see cref="ReadInboundMailHandler"/> on an interval (ADR-0056). One Worker instance reads the mailbox.</summary>
public sealed class InboundMailReaderJob(
    IServiceScopeFactory scopes,
    IOptionsMonitor<WorkerOptions> options,
    TimeProvider clock,
    ILogger<InboundMailReaderJob> logger)
    : PeriodicJob(scopes, options, clock, logger)
{
    public const string JobName = "InboundMailReader";

    /// <summary>Used when <c>Worker:Jobs:InboundMailReader</c> leaves the batch size unset (zero or missing).</summary>
    private const int DefaultBatchSize = 50;

    protected override string Name => JobName;

    protected override async Task RunOnceAsync(IServiceProvider scoped, CancellationToken cancellationToken)
    {
        var currentOptions = scoped.GetRequiredService<IOptionsMonitor<WorkerOptions>>();
        var jobOptions = currentOptions.CurrentValue.Jobs.GetValueOrDefault(Name) ?? new JobOptions();
        var batch = jobOptions.BatchSize > 0 ? jobOptions.BatchSize : DefaultBatchSize;

        await scoped.GetRequiredService<ReadInboundMailHandler>().HandleAsync(batch, cancellationToken);
    }
}
