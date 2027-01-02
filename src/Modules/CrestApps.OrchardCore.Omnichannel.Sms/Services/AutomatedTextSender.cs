using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Telemetry;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Services;

/// <summary>
/// Sends the texts the automated SMS conversations write: the opening message, every reply and every follow-up. Each one
/// asks the outbound rules first, leaves through the provider that owns the sending number, and is measured as a send on
/// <see cref="MessagingTelemetry.SendDuration"/>, as the messaging workspace's own sends are.
/// </summary>
public sealed class AutomatedTextSender
{
    private readonly OutboundTexts _texts;
    private readonly ActivityOutboundRequests _requests;
    private readonly IOutboundRulesGate _gate;
    private readonly ISmsProviderRouter _router;

    /// <summary>
    /// Initializes a new instance of the <see cref="AutomatedTextSender"/> class.
    /// </summary>
    /// <param name="texts">Asks the outbound rules for a text and keeps what came of it.</param>
    /// <param name="requests">Describes an activity's contact to the rules.</param>
    /// <param name="gate">Decides ahead of a text that takes work to write.</param>
    /// <param name="router">Picks the provider that owns the sending number.</param>
    public AutomatedTextSender(
        OutboundTexts texts,
        ActivityOutboundRequests requests,
        IOutboundRulesGate gate,
        ISmsProviderRouter router)
    {
        _texts = texts;
        _requests = requests;
        _gate = gate;
        _router = router;
    }

    /// <summary>
    /// Asks whether a text may be sent, before it is written. <see cref="SendAsync"/> asks again with the same key.
    /// </summary>
    /// <param name="activity">The activity the conversation belongs to.</param>
    /// <param name="sourceKey">What the text is, an <see cref="OmnichannelOutboundSources"/> value.</param>
    /// <param name="attemptKey">The key of the text.</param>
    /// <param name="from">The sending number.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<OutboundDecision> DecideAsync(
        OmnichannelActivity activity,
        string sourceKey,
        string attemptKey,
        string from,
        CancellationToken cancellationToken = default)
    {
        var request = await CreateRequestAsync(activity, sourceKey, attemptKey, cancellationToken);

        return await _gate.DecideAsync(request with { CallerId = _texts.ReadNumber(from) }, cancellationToken);
    }

    /// <summary>
    /// Sends a text to the activity's contact, when the outbound rules allow it now.
    /// </summary>
    /// <param name="activity">The activity the conversation belongs to.</param>
    /// <param name="sourceKey">What the text is, an <see cref="OmnichannelOutboundSources"/> value.</param>
    /// <param name="attemptKey">The key of the text, which stays the same when the same text is sent again.</param>
    /// <param name="message">The text.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<AutomatedTextResult> SendAsync(
        OmnichannelActivity activity,
        string sourceKey,
        string attemptKey,
        SmsMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var request = await CreateRequestAsync(activity, sourceKey, attemptKey, cancellationToken);
        var permission = await _texts.AuthorizeAsync(request, message, cancellationToken);

        if (!permission.IsAllowed)
        {
            return new AutomatedTextResult
            {
                Decision = permission.Decision,
                Reason = permission.Reason,
                Body = message.Body,
            };
        }

        using var telemetry = MessagingTelemetry.StartSend(OmnichannelConstants.Channels.Sms);

        try
        {
            var result = await _router.SendAsync(permission.Message, permission.Permit, cancellationToken);

            if (result.Succeeded)
            {
                telemetry.Complete(MessagingTelemetry.SendResults.Sent);
            }
            else
            {
                telemetry.Complete(MessagingTelemetry.SendResults.Failed, CrestAppsOrchardCoreTelemetry.OutcomeError);
            }

            // The text has left or not by now, so this is kept also when the run is stopped.
            await _texts.ReportAsync(permission, result.Succeeded, cancellationToken: CancellationToken.None);

            return new AutomatedTextResult
            {
                Decision = permission.Decision,
                Succeeded = result.Succeeded,
                Body = permission.Message.Body,
            };
        }
        catch (Exception ex)
        {
            telemetry.Fail(ex);

            throw;
        }
    }

    private async Task<OutboundContactRequest> CreateRequestAsync(
        OmnichannelActivity activity,
        string sourceKey,
        string attemptKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentException.ThrowIfNullOrEmpty(attemptKey);

        var request = await _requests.CreateAsync(activity, sourceKey, _texts.ReadNumber(activity.PreferredDestination), cancellationToken);

        return request with
        {
            // An answer has the purpose of answers, whatever the campaign that began the conversation is for.
            Purpose = sourceKey == OmnichannelOutboundSources.AITextReply ? null : request.Purpose,
            ConversationId = activity.AISessionId,
            AttemptKey = attemptKey,
        };
    }
}
