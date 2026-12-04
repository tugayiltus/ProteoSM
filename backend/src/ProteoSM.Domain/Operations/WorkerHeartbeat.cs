using ProteoSM.Domain.Common;

namespace ProteoSM.Domain.Operations;

/// <summary>
/// Last run outcome for one (job, instance) pair. One row per running job/instance combination; shown on
/// <c>/admin/system</c> so a stale or failing job is visible (ADR-0014).
/// </summary>
public sealed class WorkerHeartbeat : Entity
{
    public const int JobMaxLength = 100;
    public const int InstanceMaxLength = 200;
    public const int ErrorMaxLength = 2000;

    private WorkerHeartbeat()
    {
    }

    public string Job { get; private set; } = string.Empty;
    public string Instance { get; private set; } = string.Empty;
    public DateTimeOffset LastRunAt { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>The <see cref="LastRunAt"/> a backup alert was already written for (<see cref="BackupJobs"/>, ADR-0057); null for Worker jobs.</summary>
    public DateTimeOffset? AlertedRunAt { get; private set; }

    public static WorkerHeartbeat Create(string job, string instance, DateTimeOffset lastRunAt, string? lastError) =>
        new()
        {
            Job = job,
            Instance = instance,
            LastRunAt = lastRunAt,
            LastError = Truncate(lastError),
        };

    /// <summary>Records another run's outcome; <paramref name="lastError"/> null on success.</summary>
    public void Record(DateTimeOffset lastRunAt, string? lastError)
    {
        LastRunAt = lastRunAt;
        LastError = Truncate(lastError);
    }

    /// <summary>Marks the current run as announced; false when it already was, so one run is announced once.</summary>
    public bool MarkAlerted()
    {
        if (AlertedRunAt == LastRunAt)
        {
            return false;
        }

        AlertedRunAt = LastRunAt;
        return true;
    }

    /// <summary>An exception message has no length limit; <see cref="ErrorMaxLength"/> is the column's.</summary>
    private static string? Truncate(string? lastError) =>
        lastError is { Length: > ErrorMaxLength } ? lastError[..ErrorMaxLength] : lastError;
}
