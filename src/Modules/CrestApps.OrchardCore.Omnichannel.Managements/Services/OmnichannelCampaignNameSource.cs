using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// Names the campaigns of the decisions about calls and texts.
/// </summary>
public sealed class OmnichannelCampaignNameSource : IOutboundCampaignNameSource
{
    private readonly ICatalog<OmnichannelCampaign> _campaigns;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelCampaignNameSource"/> class.
    /// </summary>
    /// <param name="campaigns">The campaigns.</param>
    public OmnichannelCampaignNameSource(ICatalog<OmnichannelCampaign> campaigns)
    {
        _campaigns = campaigns;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> FindAsync(IReadOnlyCollection<string> campaignIds, CancellationToken cancellationToken = default)
        => (await _campaigns.GetAsync(campaignIds, cancellationToken))
            .Where(campaign => !string.IsNullOrEmpty(campaign.DisplayText))
            .ToDictionary(campaign => campaign.ItemId, campaign => campaign.DisplayText, StringComparer.Ordinal);
}
