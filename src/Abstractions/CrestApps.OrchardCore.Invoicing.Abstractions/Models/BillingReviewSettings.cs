namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// The settings of billing review, under Settings &gt; Invoicing.
/// </summary>
public sealed class BillingReviewSettings
{
    /// <summary>
    /// Gets or sets the grouping policy of customers that don't choose one, such as <c>Agreement</c>; <c>Combined</c>
    /// puts all of a customer's items in a currency on one invoice.
    /// </summary>
    public string DefaultGroupingPolicy { get; set; } = InvoicingConstants.BillingReview.CombinedPolicy;

    /// <summary>
    /// Gets or sets how many days before today the cut-off day of a posting starts at, such as 0 for today.
    /// </summary>
    public int DefaultCutOffDays { get; set; }
}
