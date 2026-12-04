namespace ProteoSM.Domain.Notifications;

/// <summary>
/// Fixed `{{name}}` variables available to email templates (spec §3.4), scoped per <see cref="NotificationEventTypes"/>.
/// Saving a template with a name outside <see cref="AllVariables"/> fails with `email_templates.unknown_variable`;
/// a known name not allowed for that event fails with `email_templates.variable_not_allowed` (ADR-0016).
/// </summary>
public static class TemplateVariables
{
    public const string TicketNumber = "ticketNumber";
    public const string Subject = "subject";
    public const string Status = "status";
    public const string Resolution = "resolution";
    public const string CompletedAt = "completedAt";
    public const string TicketUrl = "ticketUrl";
    public const string RatingUrl = "ratingUrl";
    public const string RecipientName = "recipientName";
    public const string ActionUrl = "actionUrl";
    public const string ExpiresAt = "expiresAt";
    public const string SlaMetric = "slaMetric";
    public const string DueAt = "dueAt";
    public const string TaskNumber = "taskNumber";
    public const string TaskUrl = "taskUrl";
    public const string TeamName = "teamName";
    public const string DueDate = "dueDate";
    public const string ChangeNumber = "changeNumber";
    public const string ChangeUrl = "changeUrl";
    public const string WindowStart = "windowStart";
    public const string WindowEnd = "windowEnd";
    public const string Risk = "risk";
    public const string Reason = "reason";
    public const string LicenceName = "licenceName";
    public const string LicenceUrl = "licenceUrl";
    public const string SoftwareName = "softwareName";
    public const string ExpiresOn = "expiresOn";
    public const string ProblemNumber = "problemNumber";
    public const string ProblemUrl = "problemUrl";
    public const string Impact = "impact";
    public const string BackupJob = "backupJob";
    public const string LastRunAt = "lastRunAt";
    public const string ErrorText = "errorText";
    public const string SystemUrl = "systemUrl";

    /// <summary>
    /// Variables whose line is left out of the rendered text when every variable on it is line-optional and empty
    /// (see <see cref="TemplateRenderer.Render"/>); lets a label line disappear with its value. Not a condition syntax.
    /// </summary>
    public static readonly IReadOnlySet<string> LineOptional = new HashSet<string>(StringComparer.Ordinal) { RatingUrl };

    private static readonly IReadOnlySet<string> TicketCommon = new HashSet<string>(StringComparer.Ordinal)
    {
        TicketNumber, Subject, Status, TicketUrl, RecipientName,
    };

    private static readonly IReadOnlySet<string> TicketCompletedSet = Union(TicketCommon, Resolution, CompletedAt, RatingUrl);

    private static readonly IReadOnlySet<string> SlaSet = Union(TicketCommon, SlaMetric, DueAt);

    private static readonly IReadOnlySet<string> TaskSet = new HashSet<string>(StringComparer.Ordinal)
    {
        TaskNumber, Subject, Status, TeamName, DueDate, TaskUrl, RecipientName,
    };

    private static readonly IReadOnlySet<string> ChangeSet = new HashSet<string>(StringComparer.Ordinal)
    {
        ChangeNumber, Subject, Status, WindowStart, WindowEnd, Risk, Reason, ChangeUrl, RecipientName,
    };

    private static readonly IReadOnlySet<string> BackupSet = new HashSet<string>(StringComparer.Ordinal)
    {
        BackupJob, LastRunAt, ErrorText, SystemUrl, RecipientName,
    };

    private static readonly IReadOnlySet<string> LicenceSet = new HashSet<string>(StringComparer.Ordinal)
    {
        LicenceName, SoftwareName, ExpiresOn, TeamName, LicenceUrl, RecipientName,
    };

    private static readonly IReadOnlySet<string> ProblemSet = new HashSet<string>(StringComparer.Ordinal)
    {
        ProblemNumber, Subject, Status, Impact, TeamName, ProblemUrl, RecipientName,
    };

    /// <summary>A problem timer has one target, so its SLA events carry the due time but no metric.</summary>
    private static readonly IReadOnlySet<string> ProblemSlaSet = Union(ProblemSet, DueAt);

    private static readonly IReadOnlySet<string> AccountSet = new HashSet<string>(StringComparer.Ordinal)
    {
        RecipientName, ActionUrl, ExpiresAt,
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> AllowedByEvent = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
        [NotificationEventTypes.TicketCreated] = TicketCommon,
        [NotificationEventTypes.TicketAssigned] = TicketCommon,
        [NotificationEventTypes.TaskAssigned] = TaskSet,
        [NotificationEventTypes.ChangeApprovalRequested] = ChangeSet,
        [NotificationEventTypes.ChangeApprovalDecided] = ChangeSet,
        [NotificationEventTypes.ChangeBackoutStarted] = ChangeSet,
        [NotificationEventTypes.PublicReply] = TicketCommon,
        [NotificationEventTypes.ApprovalRequested] = TicketCommon,
        [NotificationEventTypes.ApprovalDecided] = TicketCommon,
        [NotificationEventTypes.TicketCompleted] = TicketCompletedSet,
        [NotificationEventTypes.SlaWarning] = SlaSet,
        [NotificationEventTypes.SlaBreached] = SlaSet,
        [NotificationEventTypes.SlaEscalated] = SlaSet,
        [NotificationEventTypes.ProblemSlaWarning] = ProblemSlaSet,
        [NotificationEventTypes.ProblemSlaBreached] = ProblemSlaSet,
        [NotificationEventTypes.ProblemCreated] = ProblemSet,
        [NotificationEventTypes.ProblemAssigned] = ProblemSet,
        [NotificationEventTypes.ProblemKnownError] = ProblemSet,
        [NotificationEventTypes.ProblemResolved] = ProblemSet,
        // The requester of a linked incident must learn nothing about the problem itself (ADR-0034), so only ticket data.
        [NotificationEventTypes.TicketCauseFound] = TicketCommon,
        [NotificationEventTypes.TicketCauseResolved] = TicketCommon,
        [NotificationEventTypes.LicenceExpiring] = LicenceSet,
        [NotificationEventTypes.BackupFailed] = BackupSet,
        [NotificationEventTypes.AccountActivation] = AccountSet,
        [NotificationEventTypes.PasswordReset] = AccountSet,
    };

    /// <summary>Every variable name recognized anywhere, regardless of event; a name outside this set is unknown.</summary>
    public static readonly IReadOnlySet<string> AllVariables = new HashSet<string>(StringComparer.Ordinal)
    {
        TicketNumber, Subject, Status, Resolution, CompletedAt, TicketUrl, RatingUrl, RecipientName, ActionUrl, ExpiresAt, SlaMetric, DueAt,
        TaskNumber, TaskUrl, TeamName, DueDate,
        ChangeNumber, ChangeUrl, WindowStart, WindowEnd, Risk, Reason,
        LicenceName, LicenceUrl, SoftwareName, ExpiresOn,
        ProblemNumber, ProblemUrl, Impact,
        BackupJob, LastRunAt, ErrorText, SystemUrl,
    };

    /// <summary>The variable names an admin may use for <paramref name="eventType"/> (one of <see cref="NotificationEventTypes"/>).</summary>
    public static IReadOnlySet<string> AllowedFor(string eventType) =>
        AllowedByEvent.TryGetValue(eventType, out var allowed)
            ? allowed
            : throw new ArgumentOutOfRangeException(nameof(eventType), eventType, "Unknown notification event type.");

    private static IReadOnlySet<string> Union(IReadOnlySet<string> baseSet, params string[] extra)
    {
        var set = new HashSet<string>(baseSet, StringComparer.Ordinal);
        foreach (var item in extra)
        {
            set.Add(item);
        }

        return set;
    }
}
