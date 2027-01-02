namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// What happens to a time approval, kept in its history and told to observers.
/// </summary>
public static class TimeApprovalActions
{
    /// <summary>The period was submitted.</summary>
    public const string Submitted = "Submitted";

    /// <summary>The submission or the approval was taken back.</summary>
    public const string Recalled = "Recalled";

    /// <summary>The period was approved.</summary>
    public const string Approved = "Approved";

    /// <summary>The period was sent back.</summary>
    public const string Rejected = "Rejected";

    /// <summary>The period's billable time was posted.</summary>
    public const string Posted = "Posted";

    /// <summary>An approved entry was corrected by a reversal.</summary>
    public const string Reversed = "Reversed";
}
