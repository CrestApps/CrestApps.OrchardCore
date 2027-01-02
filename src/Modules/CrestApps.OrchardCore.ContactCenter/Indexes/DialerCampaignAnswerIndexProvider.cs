using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ContactCenter.Indexes;

/// <summary>
/// Maps the dialer's answered and abandoned calls to <see cref="DialerCampaignAnswerIndex"/>.
/// </summary>
public sealed class DialerCampaignAnswerIndexProvider : IndexProvider<InteractionEvent>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DialerCampaignAnswerIndexProvider"/> class.
    /// </summary>
    public DialerCampaignAnswerIndexProvider()
    {
        CollectionName = ContactCenterStorage.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<InteractionEvent> context)
    {
        context
            .For<DialerCampaignAnswerIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(Build);
    }

    internal static DialerCampaignAnswerIndex Build(InteractionEvent interactionEvent)
    {
        var isAnswered = string.Equals(interactionEvent.EventType, ContactCenterConstants.Events.DialerLiveAnswered, StringComparison.Ordinal);
        var isAbandoned = string.Equals(interactionEvent.EventType, ContactCenterConstants.Events.DialerCallAbandoned, StringComparison.Ordinal);

        if (!isAnswered && !isAbandoned)
        {
            return null;
        }

        string campaignId = null;

        interactionEvent.GetData<CallLifecycleEventData>()?.Details?.TryGetValue(DialerCallMetadata.CampaignIdDetail, out campaignId);

        if (string.IsNullOrEmpty(campaignId))
        {
            return null;
        }

        return new DialerCampaignAnswerIndex
        {
            CampaignId = campaignId,
            DayUtc = interactionEvent.OccurredUtc.Date,
            Answered = isAnswered ? 1 : 0,
            Abandoned = isAbandoned ? 1 : 0,
        };
    }
}
