namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// One thing billing review did to a billable item, kept on it so adjustments are audited with what they changed.
/// </summary>
public sealed class BillableItemAdjustment
{
    /// <summary>
    /// Gets or sets what was done, one of <see cref="BillableReviewActions"/>.
    /// </summary>
    public string Action { get; set; }

    /// <summary>
    /// Gets or sets when, in UTC.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who did it, or <see langword="null"/> for billing review itself (a rule).
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the name of who did it, kept for the history.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the item before.
    /// </summary>
    public BillableItemValues Before { get; set; }

    /// <summary>
    /// Gets or sets the item after.
    /// </summary>
    public BillableItemValues After { get; set; }

    /// <summary>
    /// Gets or sets the posting rule that did it, or <see langword="null"/> for a person or a workflow.
    /// </summary>
    public string PostingRuleId { get; set; }
}
