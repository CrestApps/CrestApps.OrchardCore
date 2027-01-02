namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// A named administrator's word that the site's own lawyer reviewed a rule.
/// </summary>
public sealed class RuleConfirmation
{
    /// <summary>
    /// Gets or sets the rule's id.
    /// </summary>
    public string RuleId { get; set; }

    /// <summary>
    /// Gets or sets the hash of the rule as it was reviewed. A rule that changed has to be confirmed again.
    /// </summary>
    public string RuleHash { get; set; }

    /// <summary>
    /// Gets or sets the last day the review counts.
    /// </summary>
    public DateOnly ReviewDue { get; set; }
}
