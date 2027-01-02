using CrestApps.Core.Support;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Telemetry;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;

/// <summary>
/// The default <see cref="IMessagingBroadcastService"/>: hands a queued broadcast to the outreach engine, which sends it
/// to each recipient on their own (no cross-visibility), a page at a time, skipping recipients who opted out and holding
/// the sends in the channel's quiet hours. The messages open no conversation; a conversation opens when a recipient
/// replies. The broadcast keeps its recipient list and shows the run's progress, with the messages the channel held
/// back counted as queued until the outbox sends them.
/// </summary>
public sealed class MessagingBroadcastService : IMessagingBroadcastService
{
    private readonly IMessagingBroadcastStore _broadcastStore;
    private readonly IOutreachEngine _outreachEngine;
    private readonly IEnumerable<IOutreachAudienceProvider> _audienceProviders;
    private readonly IEnumerable<IBulkSendCheck> _bulkSendChecks;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingBroadcastService"/> class.
    /// </summary>
    /// <param name="broadcastStore">The broadcast store.</param>
    /// <param name="outreachEngine">The outreach engine that sends the broadcasts.</param>
    /// <param name="audienceProviders">The audiences a broadcast can be sent to, such as a mailing list.</param>
    /// <param name="bulkSendChecks">The checks a sending address must pass to send bulk mail.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public MessagingBroadcastService(
        IMessagingBroadcastStore broadcastStore,
        IOutreachEngine outreachEngine,
        IEnumerable<IOutreachAudienceProvider> audienceProviders,
        IEnumerable<IBulkSendCheck> bulkSendChecks,
        IClock clock,
        ILogger<MessagingBroadcastService> logger)
    {
        _broadcastStore = broadcastStore;
        _outreachEngine = outreachEngine;
        _audienceProviders = audienceProviders;
        _bulkSendChecks = bulkSendChecks;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        var pending = new List<MessagingBroadcast>();
        pending.AddRange(await _broadcastStore.GetByStatusAsync(MessagingBroadcastStatus.Running, cancellationToken));
        pending.AddRange(await _broadcastStore.GetByStatusAsync(MessagingBroadcastStatus.Queued, cancellationToken));

        foreach (var broadcast in pending)
        {
            await ProcessAsync(broadcast, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task ProcessAsync(MessagingBroadcast broadcast, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(broadcast);

        // Already handed to the engine, which reports its progress back on the broadcast.
        if (!string.IsNullOrEmpty(broadcast.OutreachRunId))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(broadcast.Channel) || string.IsNullOrWhiteSpace(broadcast.ServiceAddress) || string.IsNullOrWhiteSpace(broadcast.Body))
        {
            broadcast.Status = MessagingBroadcastStatus.Failed;
            broadcast.CompletedUtc = _clock.UtcNow;
            await _broadcastStore.UpdateAsync(broadcast, cancellationToken);

            _logger.LogWarning("Broadcast {BroadcastId} failed: a channel, a sending address and a body are required.", broadcast.ItemId.SanitizeLogValue());
            MessagingTelemetry.RecordBroadcast(null, MessagingTelemetry.BroadcastResults.Rejected);

            return;
        }

        // Checked again as the broadcast starts, not only when it was queued: the sending address may have moved since to
        // a transport that can't add the one-click unsubscribe headers mailbox providers require of bulk mail.
        if (await _bulkSendChecks.FindProblemAsync(broadcast.Channel, broadcast.ServiceAddress, cancellationToken) is not null)
        {
            broadcast.Status = MessagingBroadcastStatus.Failed;
            broadcast.CompletedUtc = _clock.UtcNow;
            await _broadcastStore.UpdateAsync(broadcast, cancellationToken);

            // The problem's text is left out of the log: it names the sending address.
            _logger.LogWarning("Broadcast {BroadcastId} failed: its sending address on the {Channel} channel can't send bulk messages.", broadcast.ItemId.SanitizeLogValue(), broadcast.Channel.SanitizeLogValue());
            MessagingTelemetry.RecordBroadcast(broadcast.Channel, MessagingTelemetry.BroadcastResults.Rejected);

            return;
        }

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
        if (!string.IsNullOrEmpty(broadcast.AudienceProvider) && !await ConfigureAudienceAsync(broadcast, run, cancellationToken))
        {
            broadcast.Status = MessagingBroadcastStatus.Failed;
            broadcast.CompletedUtc = _clock.UtcNow;
            await _broadcastStore.UpdateAsync(broadcast, cancellationToken);

            _logger.LogWarning("Broadcast {BroadcastId} failed: its audience can't be sent to any more.", broadcast.ItemId.SanitizeLogValue());
            MessagingTelemetry.RecordBroadcast(null, MessagingTelemetry.BroadcastResults.Rejected);

            return;
        }

        run = await _outreachEngine.StartAsync(run, cancellationToken);

        broadcast.OutreachRunId = run.ItemId;
        broadcast.Status = MessagingBroadcastStatus.Running;
        await _broadcastStore.UpdateAsync(broadcast, cancellationToken);

        MessagingTelemetry.RecordBroadcast(broadcast.Channel, MessagingTelemetry.BroadcastResults.Started);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.BroadcastStarted(broadcast.ItemId.SanitizeLogValue(), broadcast.Channel.SanitizeLogValue(), run.ItemId.SanitizeLogValue());
        }
    }

    private async Task<bool> ConfigureAudienceAsync(MessagingBroadcast broadcast, OutreachRun run, CancellationToken cancellationToken)
    {
        var provider = _audienceProviders.FirstOrDefault(candidate => string.Equals(candidate.Name, broadcast.AudienceProvider, StringComparison.Ordinal));

        return provider is not null
            && provider.Supports(broadcast.Channel)
            && await provider.ConfigureAsync(run, broadcast.AudienceId, cancellationToken);
    }
}
