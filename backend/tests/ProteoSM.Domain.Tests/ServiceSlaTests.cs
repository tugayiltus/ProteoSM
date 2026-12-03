using ProteoSM.Domain.Common;
using ProteoSM.Domain.Sla;
using ProteoSM.Domain.Tickets;

namespace ProteoSM.Domain.Tests;

/// <summary>Service-specific targets and the 7/24 calendar (ADR-0050).</summary>
public sealed class ServiceSlaTests
{
    private const int DefaultMinutes = 480;
    private const int ServiceMinutes = 30;
    private const int RequestTypeMinutes = 120;
    private const int WarningPercent = 75;
    private const int SecondsPerMinute = 60;
    private const int TwoHours = 2;

    private static readonly Guid VersionId = Guid.NewGuid();
    private static readonly Guid ServiceId = Guid.NewGuid();
    private static readonly Guid OtherServiceId = Guid.NewGuid();
    private static readonly Guid RequestTypeId = Guid.NewGuid();
    private static readonly WorkingRange OfficeHours = new(new TimeOnly(9, 0), new TimeOnly(18, 0));

    private static readonly BusinessCalendarRules Company = new(
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul"),
        new Dictionary<DayOfWeek, WorkingRange>
        {
            [DayOfWeek.Monday] = OfficeHours,
            [DayOfWeek.Tuesday] = OfficeHours,
            [DayOfWeek.Wednesday] = OfficeHours,
            [DayOfWeek.Thursday] = OfficeHours,
            [DayOfWeek.Friday] = OfficeHours,
        },
        new HashSet<DateOnly>());

    // 2026-01-05 is a Monday; Istanbul is +03:00 all year.
    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new DateTimeOffset(2026, 1, day, hour, minute, 0, TimeSpan.FromHours(3)).ToUniversalTime();

    private static SlaTarget Base(Priority priority, SlaMetric metric, int minutes = DefaultMinutes) =>
        SlaTarget.Create(VersionId, TicketKind.Request, priority, null, metric, minutes, WarningPercent);

    private static SlaTarget ForService(Priority priority, SlaMetric metric, bool alwaysOpen = true, Guid? serviceId = null) =>
        SlaTarget.Create(VersionId, TicketKind.Request, priority, null, metric, ServiceMinutes, WarningPercent, serviceId ?? ServiceId, alwaysOpen);

    private static SlaPolicySnapshot Snapshot(params SlaTarget[] targets) => new(VersionId, targets, []);

    [Fact]
    public void Always_rules_count_wall_clock_time()
    {
        var from = At(10, 23, 50); // Saturday night

        Assert.Equal(TwoHours * 3600, BusinessTimeCalculator.SecondsBetween(BusinessCalendarRules.Always, from, from.AddHours(TwoHours)));
        Assert.Equal(At(11, 0, 20), BusinessTimeCalculator.AddSeconds(BusinessCalendarRules.Always, from, ServiceMinutes * SecondsPerMinute));
    }

    [Fact]
    public void Service_target_wins_over_the_default()
    {
        var snapshot = Snapshot(Base(Priority.P2, SlaMetric.FirstResponse), ForService(Priority.P2, SlaMetric.FirstResponse));

        var target = snapshot.TargetFor(TicketKind.Request, Priority.P2, null, SlaMetric.FirstResponse, ServiceId);

        Assert.Equal(ServiceMinutes, target.TargetMinutes);
        Assert.Equal(SlaTargetRule.Service, target.Rule);
        Assert.True(target.AlwaysOpen);
    }

    [Fact]
    public void Other_service_or_metric_falls_back_to_the_default()
    {
        var snapshot = Snapshot(
            Base(Priority.P2, SlaMetric.FirstResponse),
            Base(Priority.P2, SlaMetric.Resolution),
            ForService(Priority.P2, SlaMetric.FirstResponse));

        Assert.Equal(SlaTargetRule.Default, snapshot.TargetFor(TicketKind.Request, Priority.P2, null, SlaMetric.FirstResponse, OtherServiceId).Rule);
        Assert.Equal(SlaTargetRule.Default, snapshot.TargetFor(TicketKind.Request, Priority.P2, null, SlaMetric.Resolution, ServiceId).Rule);
    }

    [Fact]
    public void Request_type_target_wins_over_the_service_target()
    {
        var snapshot = Snapshot(
            Base(Priority.P2, SlaMetric.FirstResponse),
            ForService(Priority.P2, SlaMetric.FirstResponse),
            SlaTarget.Create(VersionId, TicketKind.Request, Priority.P2, RequestTypeId, SlaMetric.FirstResponse, RequestTypeMinutes, WarningPercent));

        var target = snapshot.TargetFor(TicketKind.Request, Priority.P2, RequestTypeId, SlaMetric.FirstResponse, ServiceId);

        Assert.Equal(RequestTypeMinutes, target.TargetMinutes);
        Assert.Equal(SlaTargetRule.RequestType, target.Rule);
    }

    [Fact]
    public void Always_open_needs_a_service_and_a_service_target_takes_no_request_type()
    {
        Assert.Throws<DomainException>(() =>
            SlaTarget.Create(VersionId, TicketKind.Request, Priority.P2, null, SlaMetric.FirstResponse, ServiceMinutes, WarningPercent, null, alwaysOpen: true));
        Assert.Throws<DomainException>(() =>
            SlaTarget.Create(VersionId, TicketKind.Request, Priority.P2, RequestTypeId, SlaMetric.FirstResponse, ServiceMinutes, WarningPercent, ServiceId));
    }

    [Fact]
    public void Policy_completeness_ignores_service_rows()
    {
        var targets = new List<SlaTarget> { ForService(Priority.P2, SlaMetric.FirstResponse, alwaysOpen: false) };

        Assert.Equal(
            SlaPolicyVersion.FindMissingCells([]).Count,
            SlaPolicyVersion.FindMissingTargets(targets).Count);
    }

    [Fact]
    public void Always_open_instance_runs_through_the_night()
    {
        var instance = SlaInstance.Start(Guid.NewGuid(), SlaMetric.FirstResponse, ForService(Priority.P2, SlaMetric.FirstResponse), VersionId, At(10, 23, 50), Company, false, null);

        Assert.Equal(At(11, 0, 20), instance.DueAt);
        Assert.True(instance.AlwaysOpen);
        Assert.Equal(SlaTargetRule.Service, instance.TargetRule);
        Assert.Equal(-(long)ServiceMinutes * SecondsPerMinute, instance.RemainingSeconds(At(11, 0, 50), Company));
    }

    [Fact]
    public void Target_change_counts_the_past_on_the_old_calendar_and_the_rest_on_the_new_one()
    {
        // Monday 17:00 company time, one business hour used by 18:00; then 7/24 from 18:00.
        var instance = SlaInstance.Start(Guid.NewGuid(), SlaMetric.FirstResponse, Base(Priority.P3, SlaMetric.FirstResponse), VersionId, At(5, 17), Company, false, null);

        instance.ChangeTarget(ForService(Priority.P2, SlaMetric.FirstResponse, alwaysOpen: true), At(5, 18), Company);

        Assert.True(instance.AlwaysOpen);
        Assert.Equal(SlaTargetRule.Service, instance.TargetRule);
        Assert.Equal(At(5, 18), instance.DueAt); // 60 business minutes already used, target 30
    }

    [Fact]
    public void Company_calendar_change_leaves_an_always_open_timer_alone()
    {
        var instance = SlaInstance.Start(Guid.NewGuid(), SlaMetric.FirstResponse, ForService(Priority.P2, SlaMetric.FirstResponse), VersionId, At(10, 23, 50), Company, false, null);
        var due = instance.DueAt;

        instance.ApplyCalendarChange(At(10, 23, 55), Company, Company with { Hours = new Dictionary<DayOfWeek, WorkingRange> { [DayOfWeek.Monday] = OfficeHours } });

        Assert.Equal(due, instance.DueAt);
        Assert.DoesNotContain(instance.Events, e => e.Kind == SlaEventKind.CalendarChanged);
    }
}
