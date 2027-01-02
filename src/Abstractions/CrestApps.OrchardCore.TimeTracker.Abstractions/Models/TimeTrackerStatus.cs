namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// A person's clock now.
/// </summary>
public sealed class TimeTrackerStatus
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the entry they are in, if they are clocked in.
    /// </summary>
    public TimeEntry Open { get; set; }

    /// <summary>
    /// Gets whether they are clocked in.
    /// </summary>
    public bool IsClockedIn => Open is not null;
}
