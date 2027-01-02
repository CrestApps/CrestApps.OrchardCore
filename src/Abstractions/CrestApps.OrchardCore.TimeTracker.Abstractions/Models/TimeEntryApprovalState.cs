namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Where a time entry is in the approval of its period.
/// </summary>
public enum TimeEntryApprovalState
{
    /// <summary>
    /// Its period is open: the entry can be changed.
    /// </summary>
    Open,

    /// <summary>
    /// Its period is submitted for approval: the entry is locked.
    /// </summary>
    Submitted,

    /// <summary>
    /// Its period is approved: the entry is locked and is corrected by a reversal.
    /// </summary>
    Approved,

    /// <summary>
    /// Its approved period is posted: the entry is rated and its billable minutes are billable items.
    /// </summary>
    Posted,
}
