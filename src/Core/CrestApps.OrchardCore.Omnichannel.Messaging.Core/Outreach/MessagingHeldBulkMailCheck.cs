using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;

/// <summary>
/// Asks again, before the outbox sends a bulk message the channel held back, whether it may still go: a held message
/// can wait hours or days for its sending address to have room, and in that time the send it belongs to may have been
/// canceled, or the person may have opted out or left the list. It applies to the messages of an outreach run (a
/// marketing campaign's), which carry the run's id, and asks the run's recipient policies as the run itself did.
/// </summary>
public sealed class MessagingHeldBulkMailCheck
{
    private readonly IOutreachEngine _engine;
    private readonly IEnumerable<IOutreachRecipientPolicy> _policies;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingHeldBulkMailCheck"/> class.
    /// </summary>
    /// <param name="engine">The outreach engine, which finds the run a message belongs to.</param>
    /// <param name="policies">The recipient policies the run asks before each message.</param>
    public MessagingHeldBulkMailCheck(IOutreachEngine engine, IEnumerable<IOutreachRecipientPolicy> policies)
    {
        _engine = engine;
        _policies = policies;
    }

    /// <summary>
    /// Returns why a held message must not be sent any more, or <see langword="null"/> when it may go.
    /// </summary>
    /// <param name="message">The held message.</param>
    /// <param name="state">The message's delivery state.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public async Task<string> GetDropReasonAsync(OmnichannelMessage message, OutboundDeliveryState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(state);

        // A broadcast's messages carry the broadcast's id, which names no run: they are left as they are.
        if (state.Purpose is not (MessagingOutboundPurpose.Broadcast or MessagingOutboundPurpose.Outreach)
            || !message.TryGet<MessagingBroadcastLink>(out var link)
            || string.IsNullOrEmpty(link?.BroadcastId)
            || await _engine.FindRunAsync(link.BroadcastId, cancellationToken) is not { } run)
        {
            return null;
        }

        if (run.Status is OutreachRunStatus.Canceled or OutreachRunStatus.Failed)
        {
            return "Not sent: the send it belongs to was canceled.";
        }

        var recipient = new OutreachRecipient { Key = message.CustomerAddress, Address = message.CustomerAddress };

        foreach (var policy in _policies)
        {
            if (await policy.GetSkipReasonAsync(run, recipient, cancellationToken) is { Length: > 0 } reason)
            {
                return $"Not sent: the recipient can't be sent to any more ({reason}).";
            }
        }

        return null;
    }
}
