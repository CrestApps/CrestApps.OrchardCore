namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// A change made to a time entry after it was recorded, kept with it.
/// </summary>
public sealed class TimeEntryChange
{
    /// <summary>
    /// Gets or sets when it was changed, in UTC.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who changed it.
    /// </summary>
    public string By { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets what it was before, such as "Work 09:00-12:00".
    /// </summary>
    public string Before { get; set; }
}
