namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// How many contacts of a campaign one rule keeps back.
/// </summary>
public sealed class OutboundPreviewReason
{
    /// <summary>
    /// Gets or sets the family of the rule.
    /// </summary>
    public string Family { get; set; }

    /// <summary>
    /// Gets or sets the place of the rule, or nothing for one of the site.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the reason.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets how many contacts it keeps back. A contact can be kept back for several reasons.
    /// </summary>
    public int Count { get; set; }
}
