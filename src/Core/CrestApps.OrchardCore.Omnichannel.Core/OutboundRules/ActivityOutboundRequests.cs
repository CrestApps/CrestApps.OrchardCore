using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;

/// <summary>
/// Describes the contact an activity stands for: whom it reaches, for which campaign, and for what purpose.
/// </summary>
public sealed class ActivityOutboundRequests
{
    /// <summary>
    /// The kind of record an activity's contact belongs to.
    /// </summary>
    public const string SubjectKind = nameof(OmnichannelActivity);

    private readonly ICatalog<OmnichannelCampaign> _campaigns;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityOutboundRequests"/> class.
    /// </summary>
    /// <param name="campaigns">Reads the campaign, which says what its contacts are for.</param>
    public ActivityOutboundRequests(ICatalog<OmnichannelCampaign> campaigns)
    {
        _campaigns = campaigns;
    }

    /// <summary>
    /// Creates the request of an activity. The caller adds the key of the attempt.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="sourceKey">The registered source that makes the contact.</param>
    /// <param name="destination">The number to reach.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundContactRequest> CreateAsync(
        OmnichannelActivity activity,
        string sourceKey,
        PhoneNumber destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentException.ThrowIfNullOrEmpty(sourceKey);

        var campaign = string.IsNullOrEmpty(activity.CampaignId)
            ? null
            : await _campaigns.FindByIdAsync(activity.CampaignId, cancellationToken);

        return new OutboundContactRequest
        {
            SourceKey = sourceKey,
            Destination = destination,
            Purpose = campaign?.ContactPurpose,
            PurposeClaimedBy = string.IsNullOrEmpty(campaign?.ContactPurpose) ? null : campaign.ContactPurposeSetBy,
            Party = string.IsNullOrEmpty(activity.ContactContentItemId)
                ? null
                : new PartyRef(PartyKinds.Contact, activity.ContactContentItemId),
            CampaignId = activity.CampaignId,
            SubjectKind = SubjectKind,
            SubjectId = activity.ItemId,
            Topic = activity.SubjectContentType,

            // The calendar a batch of automated contacts was loaded with keeps the hours narrower, at the contact's place.
            HoursScheduleId = activity.InteractionType == ActivityInteractionType.Automated ? activity.BusinessHoursCalendarId : null,
            HoursScheduleAtPersonsPlace = true,
        };
    }
}
