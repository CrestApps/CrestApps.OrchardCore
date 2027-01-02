namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Says how many of a campaign's answered calls nobody took in time.
/// </summary>
public sealed class AbandonmentFact
{
    /// <summary>
    /// Gets or sets the id of the campaign the days are counted for, or <see langword="null"/> when the call belongs to
    /// none.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the campaign's days that had an answered call, in coordinated universal time.
    /// </summary>
    public AbandonmentDay[] Days { get; set; } = [];

    /// <summary>
    /// Gets or sets whether somebody is already held for the person who answers, so the call can't outrun the agents.
    /// </summary>
    public bool AgentIsWaiting { get; set; }

    /// <summary>
    /// Gets or sets whether the limit the site set for itself is reached.
    /// </summary>
    public bool IsOwnLimitReached { get; set; }

    /// <summary>
    /// Gets or sets what is known about the site's own limit.
    /// </summary>
    public string OwnLimitDetail { get; set; }
}
