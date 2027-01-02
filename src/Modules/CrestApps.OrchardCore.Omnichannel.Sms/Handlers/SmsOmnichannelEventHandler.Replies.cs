using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using Microsoft.Extensions.Logging;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Handlers;

/// <summary>
/// Sends the AI's replies.
/// </summary>
internal sealed partial class SmsOmnichannelEventHandler
{
    // Returns the text the customer got, or null when none left. It goes through the provider that owns the endpoint's
    // number, the one the customer texted; the tenant default may be a different carrier. A text gets one reply, so the
    // key is the text it answers.
    private async Task<string> SendReplyAsync(
        OmnichannelActivity activity,
        OmnichannelChannelEndpoint endpoint,
        string answeredId,
        string body,
        CancellationToken cancellationToken)
    {
        var result = await _texts.SendAsync(
            activity,
            OmnichannelOutboundSources.AITextReply,
            $"ai-text-reply:{answeredId}",
            new SmsMessage
            {
                To = activity.PreferredDestination,
                From = endpoint.Value,
                Body = body,
            },
            cancellationToken);

        if (result.IsRefused && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("The outbound rules refuse the automated SMS reply of Activity {ActivityId}: {Reason}.", activity.ItemId.SanitizeLogValue(), result.Decision.ReasonCode);
        }

        return result.Succeeded || result.WasSentBefore ? result.Body : null;
    }
}
