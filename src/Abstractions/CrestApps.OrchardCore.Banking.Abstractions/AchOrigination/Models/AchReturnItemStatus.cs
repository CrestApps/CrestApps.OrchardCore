namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// Where a return or a notice of change stands.
/// </summary>
public enum AchReturnItemStatus
{
    /// <summary>
    /// A notice of change that waits to be applied to the bank account.
    /// </summary>
    Pending,

    /// <summary>
    /// The return closed its payment, or the notice corrected its bank account.
    /// </summary>
    Applied,

    /// <summary>
    /// A person must look at it: nothing was changed.
    /// </summary>
    NeedsReview,

    /// <summary>
    /// No entry the site sent matches it. Importing the file again looks once more.
    /// </summary>
    Unmatched,

    /// <summary>
    /// A person looked at it and settled it by hand.
    /// </summary>
    Reviewed,
}
