namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Another clock that keeps a person's time, such as a time clock that records punches, and syncs it here.
/// </summary>
public sealed class ExternalTimeClockInfo
{
    /// <summary>
    /// Gets or sets its id, kept in <see cref="TimeEntry.ManagedBy"/>.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets its name, as people know it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets where people clock in with it.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets where a manager corrects the time it keeps.
    /// </summary>
    public string ManageUrl { get; set; }

    /// <summary>
    /// Gets or sets the view component that shows the clock's own buttons on My Time, such as clocking in and
    /// starting a break; <see langword="null"/> to link to <see cref="Url"/> instead.
    /// </summary>
    public string ControlsViewComponent { get; set; }
}
