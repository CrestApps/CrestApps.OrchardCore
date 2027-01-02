namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// How many decisions of one campaign would change in the same way.
/// </summary>
public sealed class OutboundAuditGroup
{
    /// <summary>
    /// Gets or sets the campaign, or nothing when the contacts belonged to none.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets what was decided.
    /// </summary>
    public OutboundAuditAnswer Was { get; set; }

    /// <summary>
    /// Gets or sets what would be decided.
    /// </summary>
    public OutboundAuditAnswer Now { get; set; }

    /// <summary>
    /// Gets or sets how many decisions.
    /// </summary>
    public int Count { get; set; }
}
