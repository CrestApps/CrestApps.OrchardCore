namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Where a time approval is. Open and Rejected periods can be changed and submitted; Submitted, Approved and Posted
/// periods are locked.
/// </summary>
public enum TimeApprovalStatus
{
    /// <summary>
    /// The period is open: its time can be changed and it can be submitted.
    /// </summary>
    Open,

    /// <summary>
    /// The period is submitted and waits for its approvers.
    /// </summary>
    Submitted,

    /// <summary>
    /// The period is approved; its billable time is not posted yet (or posting failed and is retried).
    /// </summary>
    Approved,

    /// <summary>
    /// An approver sent the period back: it can be changed and submitted again.
    /// </summary>
    Rejected,

    /// <summary>
    /// The period is approved and its billable time is posted: rate snapshots taken and billable items made.
    /// </summary>
    Posted,
}
