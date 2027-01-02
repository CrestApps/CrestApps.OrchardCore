namespace CrestApps.OrchardCore.TimeTracker.Approvals.Models;

/// <summary>
/// A billable item that bills minutes of a time entry.
/// </summary>
public sealed class TimePostedItem
{
    /// <summary>
    /// Gets or sets the billable item's id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the minutes it bills.
    /// </summary>
    public int Minutes { get; set; }
}
