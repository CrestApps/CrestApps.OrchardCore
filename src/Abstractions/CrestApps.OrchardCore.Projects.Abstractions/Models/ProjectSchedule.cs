namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// The working time of a project: the hours of each day of the week, in local wall time, and the dates that differ.
/// Lags and durations count only its working minutes.
/// </summary>
public sealed class WorkingCalendar
{
    /// <summary>
    /// The calendar of a project without a schedule: Monday to Friday, 09:00 to 17:00.
    /// </summary>
    /// <param name="timeZoneId">The time zone, IANA.</param>
    /// <returns>The calendar.</returns>
    public static WorkingCalendar Standard(string timeZoneId)
    {
        var calendar = new WorkingCalendar { TimeZoneId = timeZoneId };

        foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
        {
            calendar.Weekly[day] = [new WorkingWindow(9 * 60, 17 * 60)];
        }

        return calendar;
    }

    /// <summary>
    /// Gets or sets the time zone the hours are in, IANA.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets the working windows of each day of the week, in order; a day without windows is not worked.
    /// </summary>
    public Dictionary<DayOfWeek, List<WorkingWindow>> Weekly { get; } = [];

    /// <summary>
    /// Gets the dates not worked at all, such as holidays.
    /// </summary>
    public HashSet<DateOnly> Holidays { get; } = [];

    /// <summary>
    /// Gets the dates worked in other hours than their day of the week, in order.
    /// </summary>
    public Dictionary<DateOnly, List<WorkingWindow>> Special { get; } = [];

    /// <summary>
    /// Gets the working windows of a date.
    /// </summary>
    /// <param name="date">The local date.</param>
    /// <returns>The windows, in order; empty when the date is not worked.</returns>
    public IReadOnlyList<WorkingWindow> WindowsOn(DateOnly date)
    {
        if (Holidays.Contains(date))
        {
            return [];
        }

        if (Special.TryGetValue(date, out var special))
        {
            return special;
        }

        return Weekly.TryGetValue(date.DayOfWeek, out var windows) ? windows : [];
    }
}

/// <summary>
/// A stretch of working time within a day, in minutes from local midnight.
/// </summary>
/// <param name="OpenMinute">The first working minute.</param>
/// <param name="CloseMinute">The minute work stops (exclusive), at most 1440.</param>
public sealed record WorkingWindow(int OpenMinute, int CloseMinute);

/// <summary>
/// A network of tasks to schedule.
/// </summary>
public sealed class ScheduleNetwork
{
    /// <summary>
    /// Gets or sets the day the project starts; the schedule starts at its first working minute at or after midnight.
    /// </summary>
    public DateOnly ProjectStart { get; set; }

    /// <summary>
    /// Gets or sets the working calendar.
    /// </summary>
    public WorkingCalendar Calendar { get; set; }

    /// <summary>
    /// Gets or sets the phases, for the rollups.
    /// </summary>
    public IReadOnlyList<SchedulePhase> Phases { get; set; } = [];

    /// <summary>
    /// Gets or sets the tasks.
    /// </summary>
    public IReadOnlyList<ScheduleTask> Tasks { get; set; } = [];
}

/// <summary>
/// A phase of a network.
/// </summary>
/// <param name="Id">The phase's id.</param>
/// <param name="ParentId">The phase it sits in, or <see langword="null"/>.</param>
public sealed record SchedulePhase(string Id, string ParentId = null);

/// <summary>
/// A task of a network.
/// </summary>
public sealed class ScheduleTask
{
    /// <summary>
    /// Gets or sets the id, unique in the network.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the duration, in working minutes; 0 is a milestone.
    /// </summary>
    public int Minutes { get; set; }

    /// <summary>
    /// Gets or sets the phase the task sits directly in, or <see langword="null"/>.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets the pinned start, in local wall time of the calendar's zone, or <see langword="null"/>.
    /// </summary>
    public DateTime? PinnedStartLocal { get; set; }

    /// <summary>
    /// Gets or sets the tasks it depends on.
    /// </summary>
    public IReadOnlyList<ScheduleLink> DependsOn { get; set; } = [];
}

/// <summary>
/// A dependency of a task of a network.
/// </summary>
/// <param name="TaskId">The predecessor.</param>
/// <param name="Type">How the tasks are linked.</param>
/// <param name="LagMinutes">The lag, in working minutes; negative is a lead.</param>
public sealed record ScheduleLink(string TaskId, ProjectDependencyType Type = ProjectDependencyType.FinishToStart, int LagMinutes = 0);

/// <summary>
/// The schedule of a network: each task's early dates, slack and critical flag, and each phase's rollup; or why the
/// network was refused, with no dates at all.
/// </summary>
public sealed class ScheduleResult
{
    /// <summary>
    /// Gets or sets why the network was refused, one of <see cref="ProjectsConstants.ScheduleErrors"/>, or
    /// <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the task the error is about, when one is.
    /// </summary>
    public string ErrorTaskId { get; set; }

    /// <summary>
    /// Gets whether the network was scheduled.
    /// </summary>
    public bool Succeeded => Error is null;

    /// <summary>
    /// Gets or sets the first working minute of the project, local wall time.
    /// </summary>
    public DateTime ProjectStartLocal { get; set; }

    /// <summary>
    /// Gets or sets the latest finish of all tasks, local wall time.
    /// </summary>
    public DateTime ProjectFinishLocal { get; set; }

    /// <summary>
    /// Gets or sets the tasks, in the order of the network.
    /// </summary>
    public IReadOnlyList<ScheduledTask> Tasks { get; set; } = [];

    /// <summary>
    /// Gets or sets the phases, in the order of the network.
    /// </summary>
    public IReadOnlyList<ScheduledPhase> Phases { get; set; } = [];
}

/// <summary>
/// A task as scheduled.
/// </summary>
public sealed class ScheduledTask
{
    /// <summary>
    /// Gets or sets the task's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the early start, as the start of its first working minute, local wall time.
    /// </summary>
    public DateTime StartLocal { get; set; }

    /// <summary>
    /// Gets or sets the early finish, as the end of its last working minute, local wall time.
    /// </summary>
    public DateTime FinishLocal { get; set; }

    /// <summary>
    /// Gets or sets the early start, in working minutes from the project start.
    /// </summary>
    public int EarlyStart { get; set; }

    /// <summary>
    /// Gets or sets the early finish, in working minutes from the project start.
    /// </summary>
    public int EarlyFinish { get; set; }

    /// <summary>
    /// Gets or sets the late start, in working minutes from the project start.
    /// </summary>
    public int LateStart { get; set; }

    /// <summary>
    /// Gets or sets the total slack, in working minutes; negative only when a pin conflicts.
    /// </summary>
    public int TotalSlackMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the task is critical: it has no slack.
    /// </summary>
    public bool Critical { get; set; }

    /// <summary>
    /// Gets or sets whether the task is pinned earlier than its predecessors allow.
    /// </summary>
    public bool PinConflict { get; set; }
}

/// <summary>
/// A phase as rolled up from its tasks.
/// </summary>
public sealed class ScheduledPhase
{
    /// <summary>
    /// Gets or sets the phase's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the earliest start of its tasks, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? StartLocal { get; set; }

    /// <summary>
    /// Gets or sets the latest finish of its tasks, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? FinishLocal { get; set; }

    /// <summary>
    /// Gets or sets the working minutes of its tasks.
    /// </summary>
    public int EffortMinutes { get; set; }
}
