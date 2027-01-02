namespace CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;

/// <summary>
/// A day of a period and its time.
/// </summary>
public sealed class TimeApprovalDay
{
    /// <summary>
    /// Gets or sets the day.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the day's time, earliest first.
    /// </summary>
    public IList<TimeApprovalEntryRow> Entries { get; set; } = [];

    /// <summary>
    /// Gets or sets the day's minutes.
    /// </summary>
    public int Minutes { get; set; }
}
