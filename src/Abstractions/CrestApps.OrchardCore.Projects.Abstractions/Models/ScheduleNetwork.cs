using CrestApps.OrchardCore.BusinessHours.Models;

namespace CrestApps.OrchardCore.Projects.Models;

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
    /// Gets or sets the working hours, with the holidays and special days: lags and durations count only its open
    /// minutes.
    /// </summary>
    public HoursSchedule Calendar { get; set; }

    /// <summary>
    /// Gets or sets the phases, for the rollups.
    /// </summary>
    public IReadOnlyList<SchedulePhase> Phases { get; set; } = [];

    /// <summary>
    /// Gets or sets the tasks.
    /// </summary>
    public IReadOnlyList<ScheduleTask> Tasks { get; set; } = [];
}
