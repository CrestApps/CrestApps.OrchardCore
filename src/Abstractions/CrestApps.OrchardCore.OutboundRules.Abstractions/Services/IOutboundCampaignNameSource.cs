namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Names campaigns, so that reports about decisions show more than their identifiers. The module that owns a kind of
/// campaign registers one.
/// </summary>
public interface IOutboundCampaignNameSource
{
    /// <summary>
    /// Finds the names of campaigns.
    /// </summary>
    /// <param name="campaignIds">The identifiers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names of the campaigns it knows, by identifier.</returns>
    Task<IReadOnlyDictionary<string, string>> FindAsync(IReadOnlyCollection<string> campaignIds, CancellationToken cancellationToken = default);
}
