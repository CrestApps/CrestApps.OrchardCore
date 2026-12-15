using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;

namespace CrestApps.OrchardCore.Marketing.ViewModels;

/// <summary>
/// A campaign as a row of the campaigns list shows it: the campaign, and how far it has got.
/// </summary>
public sealed class CampaignSummaryViewModel
{
    /// <summary>
    /// Gets or sets the campaign.
    /// </summary>
    public Campaign Campaign { get; set; }

    /// <summary>
    /// Gets or sets how far the campaign has got, with the e-mails still waiting to go out.
    /// </summary>
    public CampaignProgress Progress { get; set; }

    /// <summary>
    /// Gets the status the row shows: a campaign whose recipients were all processed while some of its e-mails still wait
    /// to go out is still sending, not sent.
    /// </summary>
    public CampaignStatus DisplayStatus
        => Campaign.Status == CampaignStatus.Sent && Progress.Queued > 0
            ? CampaignStatus.Sending
            : Campaign.Status;
}
