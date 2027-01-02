namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// A shift of a shift pattern.
/// </summary>
public class CapacityShiftRowViewModel
{
    /// <summary>Gets or sets the days it starts on.</summary>
    public List<DayOfWeek> Days { get; set; } = [];

    /// <summary>Gets or sets the start.</summary>
    public TimeOnly? Start { get; set; }

    /// <summary>Gets or sets the end; one not after the start ends the next day.</summary>
    public TimeOnly? End { get; set; }

    /// <summary>Gets or sets the unpaid break, in minutes.</summary>
    public int BreakMinutes { get; set; }
}
