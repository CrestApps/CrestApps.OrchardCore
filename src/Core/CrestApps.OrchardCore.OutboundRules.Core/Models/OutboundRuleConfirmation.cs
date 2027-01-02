using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// An administrator's word that the site's own lawyer reviewed a rule as it is now.
/// </summary>
public sealed class OutboundRuleConfirmation
{
    /// <summary>
    /// Gets or sets the rule's id.
    /// </summary>
    public string RuleId { get; set; }

    /// <summary>
    /// Gets or sets the hash of the rule that was reviewed.
    /// </summary>
    public string RuleHash { get; set; }

    /// <summary>
    /// Gets or sets the lawyer who reviewed it.
    /// </summary>
    public string Reviewer { get; set; }

    /// <summary>
    /// Gets or sets the reference of the review, such as a letter's date or number.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets the last day the review counts.
    /// </summary>
    public DateOnly ReviewDue { get; set; }

    /// <summary>
    /// Gets or sets the id of the administrator.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the name of the administrator, as it was then.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets when they confirmed it.
    /// </summary>
    public DateTime ConfirmedUtc { get; set; }

    /// <summary>
    /// Gets or sets the mark that shows it was stated on this site.
    /// </summary>
    public string Seal { get; set; }

    /// <summary>
    /// Returns what the rules read of it.
    /// </summary>
    public RuleConfirmation ToFact()
        => new()
        {
            RuleId = RuleId,
            RuleHash = RuleHash,
            ReviewDue = ReviewDue,
        };
}
