namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// How many of a campaign's answered calls reached nobody in time.
/// </summary>
public sealed class AbandonmentFact
{
    /// <summary>
    /// Gets or sets the campaign.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the days, newest or oldest first.
    /// </summary>
    public AbandonmentDay[] Days { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the calls are only placed when an agent waits for them, so none can
    /// be abandoned and the past share doesn't stop them.
    /// </summary>
    public bool AgentIsWaiting { get; set; }
}
