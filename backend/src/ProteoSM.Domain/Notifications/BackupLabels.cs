using ProteoSM.Domain.Operations;

namespace ProteoSM.Domain.Notifications;

/// <summary>Turkish texts of the <c>backup_failed</c> email variables (ADR-0057).</summary>
public static class BackupLabels
{
    /// <summary>The error text of a run that stopped reporting: there is no error, only silence.</summary>
    public const string NoRecentRun = "Yedekleme belirlenen sürede çalışmadı veya sonucunu bildirmedi.";

    private static readonly IReadOnlyDictionary<string, string> Jobs = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [BackupJobs.Archive] = "Gecelik yedek",
        [BackupJobs.Offsite] = "Sunucu dışı kopya",
    };

    public static string Of(string job) => Jobs.TryGetValue(job, out var label) ? label : job;
}
