namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// A shift that repeats on days of the week, in local wall times. One whose end is not after its start ends the next day.
/// </summary>
public sealed class CapacityShiftPattern
{
    /// <summary>
    /// Gets or sets the days it starts on.
    /// </summary>
    public List<DayOfWeek> Days { get; set; } = [];

    /// <summary>
    /// Gets or sets the local start.
    /// </summary>
    public TimeOnly Start { get; set; }

    /// <summary>
    /// Gets or sets the local end.
    /// </summary>
    public TimeOnly End { get; set; }

    /// <summary>
    /// Gets or sets the unpaid break, in minutes.
    /// </summary>
    public int BreakMinutes { get; set; }
}
