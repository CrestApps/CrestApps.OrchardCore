namespace CrestApps.OrchardCore.TimeTracker.Approvals.Models;

/// <summary>
/// What posting did to a time entry, kept on it: the minutes billed and the billable items that bill them.
/// </summary>
public sealed class TimeEntryPosting
{
    /// <summary>
    /// Gets or sets the minutes the entry's agreement doesn't cover, after rounding, the last time it was posted.
    /// </summary>
    public int BilledMinutes { get; set; }

    /// <summary>
    /// Gets or sets the minutes billed on an invoice that a reversal took off since: a credit to issue on that invoice.
    /// </summary>
    public int CreditMinutes { get; set; }

    /// <summary>
    /// Gets or sets the billable items that bill the entry: the first one, then one for each later increase once the
    /// first was invoiced.
    /// </summary>
    public List<TimePostedItem> Items { get; set; } = [];
}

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
