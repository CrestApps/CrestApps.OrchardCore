using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;

/// <summary>
/// Sends the workspace's texts: asks the outbound rules for each one, sends it through the provider that owns the sending
/// number, and keeps what came of it. Every text of the workspace goes through here.
/// </summary>
public interface ISmsTextSender
{
    /// <summary>
    /// Sends a message of the workspace.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// The outcome. A message that may be sent later is held back until then, and one the person may not get is refused
    /// with <see cref="Omnichannel.Core.OmnichannelConstants.MessagingErrorCodes.NotPermitted"/>.
    /// </returns>
    Task<MessageDispatchResult> SendAsync(MessagingOutboundMessage message, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a text for a stated reason.
    /// </summary>
    /// <param name="request">Why and for whom the text is sent.</param>
    /// <param name="message">The text.</param>
    /// <param name="mediaUrls">The public links of its pictures.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The outcome.</returns>
    Task<MessageDispatchResult> SendAsync(
        OutboundContactRequest request,
        SmsMessage message,
        IReadOnlyList<string> mediaUrls,
        CancellationToken cancellationToken = default);
}
