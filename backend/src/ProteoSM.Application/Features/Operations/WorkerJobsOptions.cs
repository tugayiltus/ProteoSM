namespace ProteoSM.Application.Features.Operations;

/// <summary>
/// The <c>Worker</c> configuration section as the API reads it: only each job's interval, so worker health can
/// compare a heartbeat's age to it. The Worker host binds the same section (its own, richer options type), and
/// both hosts ship the same <c>Worker:Jobs:&lt;name&gt;:IntervalSeconds</c> values.
/// </summary>
public sealed class WorkerJobsOptions
{
    public const string SectionName = "Worker";

    public Dictionary<string, WorkerJobInterval> Jobs { get; init; } = new();

    /// <summary>The job's configured interval, or <see cref="WorkerHealth.DefaultIntervalSeconds"/> when none is set.</summary>
    public int IntervalSecondsOf(string job) =>
        Jobs.TryGetValue(job, out var configured) && configured.IntervalSeconds > 0
            ? configured.IntervalSeconds
            : WorkerHealth.DefaultIntervalSeconds;

    /// <summary>How old the job's newest heartbeat may get before the job counts as stale.</summary>
    public TimeSpan StaleLimitOf(string job) =>
        Jobs.TryGetValue(job, out var configured) && configured.StaleAfterSeconds > 0
            ? TimeSpan.FromSeconds(configured.StaleAfterSeconds)
            : TimeSpan.FromSeconds((long)IntervalSecondsOf(job) * WorkerHealth.StaleIntervalMultiplier);
}

public sealed class WorkerJobInterval
{
    public int IntervalSeconds { get; init; }

    /// <summary>
    /// Age after which the job counts as stale; 0 means <see cref="WorkerHealth.StaleIntervalMultiplier"/> intervals.
    /// The nightly backup (not a Worker job; it reports from the backup container) needs a limit much tighter than three days (ADR-0057).
    /// </summary>
    public int StaleAfterSeconds { get; init; }
}
