namespace ProteoSM.Domain.Sla;

/// <summary>
/// The company's working calendar (ADR-0018): a time zone, one optional <see cref="WorkingRange"/> per weekday
/// (a weekday missing from <paramref name="Hours"/> is closed), and the set of holiday dates that are otherwise
/// working days. Calendar and holiday changes apply only to future accumulation (spec §5.1).
/// <paramref name="AlwaysOpen"/> marks the 7/24 calendar of a service target (ADR-0050): every second counts.
/// </summary>
public sealed record BusinessCalendarRules(
    TimeZoneInfo Zone,
    IReadOnlyDictionary<DayOfWeek, WorkingRange> Hours,
    IReadOnlySet<DateOnly> Holidays,
    bool AlwaysOpen = false)
{
    /// <summary>The 7/24 calendar: no closed hours, no holidays.</summary>
    public static BusinessCalendarRules Always { get; } =
        new(TimeZoneInfo.Utc, new Dictionary<DayOfWeek, WorkingRange>(), new HashSet<DateOnly>(), AlwaysOpen: true);
}
