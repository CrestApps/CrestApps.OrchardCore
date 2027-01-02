namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// The actions billing review records on a billable item.
/// </summary>
public static class BillableReviewActions
{
    /// <summary>
    /// Approved for the next posting.
    /// </summary>
    public const string Approve = "Approve";

    /// <summary>
    /// The quantity, price or description changed.
    /// </summary>
    public const string Adjust = "Adjust";

    /// <summary>
    /// Taken off the bill.
    /// </summary>
    public const string NonBillable = "NonBillable";

    /// <summary>
    /// Left for a later bill.
    /// </summary>
    public const string Defer = "Defer";

    /// <summary>
    /// Back to waiting for a reviewer.
    /// </summary>
    public const string Reopen = "Reopen";

    /// <summary>
    /// Put on a draft invoice.
    /// </summary>
    public const string Post = "Post";

    /// <summary>
    /// Taken off its draft invoice before the invoice was issued.
    /// </summary>
    public const string Reverse = "Reverse";

    /// <summary>
    /// The charge itself was changed on its page, which sends an approved one back to the queue.
    /// </summary>
    public const string Edit = "Edit";
}
