namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// Where a billable item stands in billing review.
/// </summary>
public enum BillableReviewState
{
    /// <summary>
    /// Waiting for a reviewer.
    /// </summary>
    Pending,

    /// <summary>
    /// Approved: the next posting puts it on a draft invoice.
    /// </summary>
    Approved,

    /// <summary>
    /// Not billed: a reviewer, or a rule of billing review, took it off the bill.
    /// </summary>
    NonBillable,

    /// <summary>
    /// Left for a later bill.
    /// </summary>
    Deferred,

    /// <summary>
    /// On a draft or issued invoice.
    /// </summary>
    Posted,
}
