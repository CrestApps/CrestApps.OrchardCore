using CrestApps.OrchardCore.OutboundRules.Data;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Chooses rules.
/// </summary>
public class OutboundRulesListOptions
{
    /// <summary>
    /// Gets or sets the text to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the place's code.
    /// </summary>
    public string Place { get; set; }

    /// <summary>
    /// Gets or sets what the rule is about.
    /// </summary>
    public string Family { get; set; }

    /// <summary>
    /// Gets or sets the review state.
    /// </summary>
    public OutboundReviewStatus? Status { get; set; }
}
