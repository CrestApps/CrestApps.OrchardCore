using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Telemetry;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;

/// <summary>
/// Sends outreach messages on the messaging channels through the two-way send path, each recipient on their own (no one
/// sees the others), as the run's actor. The messages are bulk mail, so they open no conversation: one joins a
/// conversation the recipient already has, and a conversation opens when the recipient replies. The run's
/// <see cref="OutreachRun.Channel"/> names the messaging channel, and its capabilities say whether quiet hours apply.
/// </summary>
public sealed class MessagingOutreachChannelSender : IOutreachChannelSender
{
    private readonly IMessagingConversationService _conversationService;
    private readonly IMessagingChannelResolver _channelResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingOutreachChannelSender"/> class.
    /// </summary>
    /// <param name="conversationService">The messaging conversation service.</param>
    /// <param name="channelResolver">The messaging channel resolver.</param>
    public MessagingOutreachChannelSender(
        IMessagingConversationService conversationService,
        IMessagingChannelResolver channelResolver)
    {
        _conversationService = conversationService;
        _channelResolver = channelResolver;
    }

    /// <inheritdoc/>
    public string Name
        => MessagingOutreachConstants.Sender;

    /// <inheritdoc/>
    public bool ObservesQuietHours(OutreachRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return !string.IsNullOrEmpty(run.Channel) && _channelResolver.Get(run.Channel)?.Capabilities.ObservesQuietHours == true;
    }

    /// <inheritdoc/>
    public async Task<OutreachSendResult> SendAsync(OutreachRun run, OutreachRecipient recipient, OutreachContent content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(content);

        var isBroadcast = string.Equals(run.OwnerType, MessagingOutreachConstants.BroadcastOwnerType, StringComparison.Ordinal);

        // The message carries what its held-back copies are counted under, so the outbox says what became of one it sends
        // later: the broadcast, or, for any other run (a marketing campaign), the run itself.
        var bulkSendId = isBroadcast ? run.OwnerId : run.ItemId;

        // Sent as bulk mail, so the sending address's limits apply and an email carries its unsubscribe link. An HTML
        // message (a marketing campaign) goes out as written, and the workspace keeps its text.
        var result = await _conversationService.SendDirectAsync(new MessagingDirectSendRequest
        {
            Channel = run.Channel,
            ServiceAddress = run.SenderAddress,
            ContactAddress = recipient.Address,
            Subject = content.Subject,
            Body = content.IsHtml && !string.IsNullOrWhiteSpace(content.TextBody) ? content.TextBody : content.Body,
            HtmlBody = content.IsHtml ? content.Body : null,
            UnsubscribeUrl = content.UnsubscribeUrl,
            ActingAgentId = run.ActorId,
            Purpose = MessagingOutboundPurpose.Broadcast,
            BroadcastId = bulkSendId,
        }, cancellationToken);

        // A message held back by the address's sending limits, or waiting for a retry, is queued and the outbox sends it
        // later, so it is not a failure. It is not sent yet either: the run counts it as queued until it is.
        var queued = !result.Succeeded &&
            string.Equals(result.Message?.DeliveryStatus, MessageDeliveryStatus.Queued.ToString(), StringComparison.Ordinal);

        var accepted = result.Succeeded || queued;

        if (isBroadcast)
        {
            MessagingTelemetry.RecordBroadcastRecipient(_channelResolver.Get(run.Channel)?.Name, accepted);
        }

        if (queued)
        {
            return OutreachSendResult.Queued();
        }

        return accepted
            ? OutreachSendResult.Success()
            : OutreachSendResult.Failure(result.Error);
    }
}
