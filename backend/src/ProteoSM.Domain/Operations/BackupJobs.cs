namespace ProteoSM.Domain.Operations;

/// <summary>
/// Heartbeat job names the backup container writes into <c>worker_heartbeats</c> (deploy/backup/report.sh, ADR-0057).
/// They are not Worker jobs: the nightly archive and its off-server copy report their own outcome.
/// </summary>
public static class BackupJobs
{
    public const string Archive = "Backup";
    public const string Offsite = "BackupOffsite";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Archive, Offsite };
}
