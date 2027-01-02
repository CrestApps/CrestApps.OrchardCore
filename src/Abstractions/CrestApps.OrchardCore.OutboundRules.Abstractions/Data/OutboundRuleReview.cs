namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// Whether a lawyer read a rule.
/// </summary>
public sealed class OutboundRuleReview
{
    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public OutboundReviewStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the reviewer's role.
    /// </summary>
    public string Reviewer { get; set; }

    /// <summary>
    /// Gets or sets the day of the review.
    /// </summary>
    public DateOnly? ReviewedOn { get; set; }

    /// <summary>
    /// Gets or sets the reference of the review.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets the last day the values can be relied on without looking again.
    /// </summary>
    public DateOnly ReviewDue { get; set; }
}
