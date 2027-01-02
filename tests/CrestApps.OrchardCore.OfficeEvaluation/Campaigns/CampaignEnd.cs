namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Why a campaign ended.
/// </summary>
public enum CampaignEnd
{
    /// <summary>
    /// Every run is finished.
    /// </summary>
    Finished,

    /// <summary>
    /// The money is spent. What is finished counts, and the campaign can go on with a higher limit.
    /// </summary>
    ReachedLimit,

    /// <summary>
    /// Too many runs in a row were invalid, so something is wrong with the model's address or its key.
    /// </summary>
    GaveUp,
}
