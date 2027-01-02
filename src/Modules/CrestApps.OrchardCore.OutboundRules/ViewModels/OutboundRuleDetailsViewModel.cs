using CrestApps.OrchardCore.OutboundRules.Core.Models;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// A rule with its sources.
/// </summary>
public class OutboundRuleDetailsViewModel
{
    /// <summary>
    /// Gets or sets the rule.
    /// </summary>
    public OutboundRuleEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user can confirm a review.
    /// </summary>
    public bool CanManage { get; set; }
}
