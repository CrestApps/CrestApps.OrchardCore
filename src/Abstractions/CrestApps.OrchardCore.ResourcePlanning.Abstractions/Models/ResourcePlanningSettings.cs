namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// The site's defaults for resource planning, under Settings.
/// </summary>
public sealed class ResourcePlanningSettings
{
    /// <summary>
    /// Gets or sets the minutes of a work day of a person with neither a profile nor a Staff contract.
    /// </summary>
    public int DefaultMinutesPerDay { get; set; } = 480;

    /// <summary>
    /// Gets or sets the chosen work days of a person whose profile names none; empty means Monday to Friday. Read them
    /// with <see cref="GetDefaultWorkDays"/>.
    /// </summary>
    /// <remarks>
    /// It starts empty because stored days are added to the ones a new object starts with.
    /// </remarks>
    public List<DayOfWeek> DefaultWorkDays { get; set; } = [];

    /// <summary>
    /// Gets or sets the Business Hours schedule whose closed dates are everybody's holidays, or <see langword="null"/>.
    /// </summary>
    public string HolidayScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the utilization target of a person whose profile names none, in percent.
    /// </summary>
    public int DefaultUtilizationTargetPercent { get; set; } = 80;

    /// <summary>
    /// Returns the work days of a person whose profile names none.
    /// </summary>
    /// <returns>The chosen days, or Monday to Friday when none are chosen.</returns>
    public IReadOnlyList<DayOfWeek> GetDefaultWorkDays()
        => DefaultWorkDays is { Count: > 0 } days
            ? days
            : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
}
