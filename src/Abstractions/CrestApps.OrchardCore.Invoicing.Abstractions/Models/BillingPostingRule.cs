using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// An automatic posting rule of billing review (plan M17): the billable items of a trusted source, such as an
/// agreement's recurring additions, are approved without a reviewer, up to an amount, and posted at once when the rule
/// says so.
/// </summary>
public sealed class BillingPostingRule : CatalogItem
{
    /// <summary>
    /// Gets or sets the rule's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the rule is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the source type of the items it approves, such as <c>Agreement</c>, <c>TimeEntry</c> or
    /// <c>Expense</c>; <c>Manual</c> for the charges entered by hand.
    /// </summary>
    public string SourceType { get; set; }

    /// <summary>
    /// Gets or sets the largest amount of an item it approves; a larger item waits for a reviewer. <see langword="null"/>
    /// for no limit.
    /// </summary>
    public decimal? MaximumAmount { get; set; }

    /// <summary>
    /// Gets or sets whether the items it approves are posted at once, rather than at the next posting. Only someone
    /// allowed to post billing saves a rule that posts, and the rule posts only while they still are
    /// (<see cref="PostingAuthorizedByUserId"/>); otherwise it approves.
    /// </summary>
    public bool PostImmediately { get; set; }

    /// <summary>
    /// Gets or sets the user allowed to post billing who last saved the rule with <see cref="PostImmediately"/>, whose
    /// permission the rule posts with; <see langword="null"/> when nobody did, and the rule then only approves.
    /// </summary>
    public string PostingAuthorizedByUserId { get; set; }

    /// <summary>
    /// Gets or sets whether the rule runs.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets when the rule was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the rule was last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

/// <summary>
/// The settings of billing review, under Settings &gt; Invoicing; PSA sites set them on Settings &gt; PSA.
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
