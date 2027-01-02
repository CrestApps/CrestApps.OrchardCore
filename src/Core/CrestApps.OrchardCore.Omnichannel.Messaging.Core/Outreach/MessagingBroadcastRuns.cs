using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;

/// <summary>
/// Describes a broadcast to the outreach engine: what it sends, from where, and to whom. Nothing is stored or started.
/// </summary>
public sealed class MessagingBroadcastRuns
{
    private readonly IEnumerable<IOutreachAudienceProvider> _audienceProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingBroadcastRuns"/> class.
    /// </summary>
    /// <param name="audienceProviders">The audiences a broadcast can go to, such as mailing lists.</param>
    public MessagingBroadcastRuns(IEnumerable<IOutreachAudienceProvider> audienceProviders)
    {
        _audienceProviders = audienceProviders;
    }

    /// <summary>
    /// Returns the run of a broadcast.
    /// </summary>
    /// <param name="broadcast">The broadcast.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run, or nothing when the broadcast's audience can't be sent to any more.</returns>
    public async Task<OutreachRun> CreateAsync(MessagingBroadcast broadcast, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(broadcast);

        // A broadcast that was half sent before the engine existed carries its counts over; its audience source leaves
        // out the recipients it already processed.
        var run = new OutreachRun
        {
            Name = broadcast.Name,
            OwnerType = MessagingOutreachConstants.BroadcastOwnerType,
            OwnerId = broadcast.ItemId,
            AudienceSource = MessagingOutreachConstants.BroadcastAudienceSource,
            Sender = MessagingOutreachConstants.Sender,
            Channel = broadcast.Channel,

            // The engine asks the consent service about the broadcast's channel, so a recipient who opted out (a STOP,
            // a do-not-text flag on any record holding the number) is skipped rather than sent and refused.
            ConsentChannel = broadcast.Channel,
            ConsentContactKind = ConsentContactKinds.Contact,
            SenderAddress = broadcast.ServiceAddress,
            ActorId = broadcast.OwnerAgentId,
            Template = new OutreachTemplate { Subject = broadcast.Subject, Body = broadcast.Body },
            Sent = broadcast.SentCount,
            Queued = broadcast.QueuedCount,
            Failed = broadcast.FailedCount,
            Skipped = broadcast.SkippedCount,
        };

        if (!string.IsNullOrEmpty(broadcast.ContactPurpose))
        {
            run.Properties[MessagingOutreachConstants.ContactPurposeProperty] = broadcast.ContactPurpose;
            run.Properties[MessagingOutreachConstants.ContactPurposeSetByProperty] = broadcast.ContactPurposeSetBy;
        }

        // A broadcast to an audience, such as a mailing list, lets the audience's provider set the run up: what it reads,
        // the consent it asks for, and each message's unsubscribe link.
        return string.IsNullOrEmpty(broadcast.AudienceProvider) || await ConfigureAudienceAsync(broadcast, run, cancellationToken)
            ? run
            : null;
    }

    private async Task<bool> ConfigureAudienceAsync(MessagingBroadcast broadcast, OutreachRun run, CancellationToken cancellationToken)
    {
        var provider = _audienceProviders.FirstOrDefault(candidate => string.Equals(candidate.Name, broadcast.AudienceProvider, StringComparison.Ordinal));

        return provider is not null
            && provider.Supports(broadcast.Channel)
            && await provider.ConfigureAsync(run, broadcast.AudienceId, cancellationToken);
    }
}
