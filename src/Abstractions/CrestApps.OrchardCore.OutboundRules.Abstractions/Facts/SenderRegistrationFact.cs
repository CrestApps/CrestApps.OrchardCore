namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// The registration of the number a text is sent from.
/// </summary>
public sealed class SenderRegistrationFact
{
    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public SenderRegistrationState State { get; set; }

    /// <summary>
    /// Gets or sets when the carrier last said so.
    /// </summary>
    public DateTime AsOfUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the carrier can't be asked now and this is its last answer.
    /// </summary>
    public bool IsLastKnown { get; set; }

    /// <summary>
    /// Gets or sets the id of the registered campaign.
    /// </summary>
    public string CampaignId { get; set; }
}
