using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Telnyx.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// The Phone-channel omnichannel processor. It originates an outbound Telnyx call handled by the automated AI
/// voice agent, tagging the leg's client_state with the activity so the webhook conversation loop can drive it.
/// </summary>
public sealed class VoiceOmnichannelProcessor : IOmnichannelProcessor
{
    private readonly ITelnyxVoiceAgentClient _voiceClient;
    private readonly IOutboundRulesGate _gate;
    private readonly IOutboundDecisionDescriber _describer;
    private readonly ActivityOutboundRequests _requests;
    private readonly IOptionsMonitor<TelnyxOptions> _options;
    private readonly ICatalog<OmnichannelChannelEndpoint> _channelEndpointCatalog;
    private readonly IAIChatSessionManager _chatSessionManager;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="VoiceOmnichannelProcessor"/> class.
    /// </summary>
    /// <param name="voiceClient">Places the call.</param>
    /// <param name="gate">Decides whether the call may be placed.</param>
    /// <param name="describer">Says why not.</param>
    /// <param name="requests">Describes the activity's contact to the gate.</param>
    /// <param name="options">The Telnyx settings.</param>
    /// <param name="channelEndpointCatalog">Finds the number the call is made from.</param>
    /// <param name="chatSessionManager">Keeps the conversation.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public VoiceOmnichannelProcessor(
        ITelnyxVoiceAgentClient voiceClient,
        IOutboundRulesGate gate,
        IOutboundDecisionDescriber describer,
        ActivityOutboundRequests requests,
        IOptionsMonitor<TelnyxOptions> options,
        ICatalog<OmnichannelChannelEndpoint> channelEndpointCatalog,
        IAIChatSessionManager chatSessionManager,
        IClock clock,
        ILogger<VoiceOmnichannelProcessor> logger)
    {
        _voiceClient = voiceClient;
        _gate = gate;
        _describer = describer;
        _requests = requests;
        _options = options;
        _channelEndpointCatalog = channelEndpointCatalog;
        _chatSessionManager = chatSessionManager;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Channel { get; } = OmnichannelConstants.Channels.Phone;

    /// <inheritdoc/>
    public async Task StartAsync(OmnichannelActivity activity, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(activity.PreferredDestination))
        {
            throw new InvalidOperationException($"The automated voice activity '{activity.ItemId}' has no destination to dial.");
        }

        string from = null;

        if (!string.IsNullOrWhiteSpace(activity.ChannelEndpointId))
        {
            var endpoint = await _channelEndpointCatalog.FindByIdAsync(activity.ChannelEndpointId, cancellationToken);

            if (endpoint is not null && string.Equals(endpoint.Channel, activity.Channel, StringComparison.OrdinalIgnoreCase))
            {
                from = endpoint.Value;
            }
        }

        if (string.IsNullOrWhiteSpace(from))
        {
            from = _options.CurrentValue.DefaultOutboundCallerId;
        }

        var attemptKey = GetAttemptKey(activity);
        var confirmation = await AuthorizeAsync(activity, attemptKey, from, cancellationToken);

        if (confirmation is null)
        {
            return;
        }

        // The empty AI session the conversation loop appends turns to. The greeting is spoken when the call is
        // answered, so nothing is generated here.
        if (string.IsNullOrWhiteSpace(activity.AISessionId))
        {
            var session = new AIChatSession
            {
                SessionId = UniqueId.GenerateId(),
                ProfileId = activity.AIProfileId,
                CreatedUtc = _clock.UtcNow,
                LastActivityUtc = _clock.UtcNow,
                Title = "Automated AI voice call",
            };

            await _chatSessionManager.SaveAsync(session, cancellationToken);
            activity.AISessionId = session.SessionId;
        }

        var callControlId = await _voiceClient.OriginateAsync(
            leg: confirmation.ToLeg(OutboundLegRoles.Destination),
            from: from,
            clientState: new TelnyxOutboundBridgeState
            {
                Intent = TelnyxOutboundBridgeState.AiVoiceLegIntent,
                ActivityId = activity.ItemId,
            },
            cancellationToken);

        if (string.IsNullOrWhiteSpace(callControlId))
        {
            throw new InvalidOperationException($"Failed to originate the automated voice call for activity '{activity.ItemId}'.");
        }

        activity.Status = ActivityStatus.AwaitingCustomerAnswer;

        // What the call has to say, for the conversation that starts when somebody answers.
        activity.Put(new OutboundCallDuties
        {
            AttemptKey = attemptKey,
            Kinds = [.. confirmation.Decision.Obligations.Select(obligation => obligation.Kind).Distinct(StringComparer.Ordinal)],
        });

        // When it was dialed, so a call whose answer or hangup is never reported can still be recognised as over.
        activity.Put(new AutomatedVoiceCallDial
        {
            DialedUtc = _clock.UtcNow,
            ProviderCallId = callControlId,
        });

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Originated automated AI voice call for activity '{ActivityId}' to the destination.", activity.ItemId.SanitizeLogValue());
        }
    }

    // The same call keeps its key until it's recorded as dialed, so an activity that is started twice is dialed once.
    private static string GetAttemptKey(OmnichannelActivity activity)
    {
        var dialed = activity.TryGet<AutomatedVoiceCallDial>(out var dial) ? dial.DialedUtc.Ticks : 0;

        return string.Create(CultureInfo.InvariantCulture, $"ai-voice:{activity.ItemId}:{dialed}:{activity.ProcessingAttempts}");
    }

    // Returns null when the call was placed already, by a run that stopped before it could say so.
    private async Task<OutboundConfirmation> AuthorizeAsync(
        OmnichannelActivity activity,
        string attemptKey,
        string from,
        CancellationToken cancellationToken)
    {
        var request = await _requests.CreateAsync(activity, OmnichannelOutboundSources.AIVoice, ToNumber(activity.PreferredDestination), cancellationToken);

        var confirmation = await _gate.AuthorizeAsync(
            request with
            {
                CallerId = ToNumber(from),
                AttemptKey = attemptKey,

                // What is said is written down and kept.
                IsRecorded = true,
            },
            new OutboundConfirmOptions
            {
                LegRole = OutboundLegRoles.Destination,
            },
            cancellationToken);

        if (confirmation.IsAllowed)
        {
            return confirmation;
        }

        if (confirmation.Decision.ReasonCode == OutboundReasonCodes.AttemptAlreadyUsed)
        {
            _logger.LogWarning("The call of AI voice activity '{ActivityId}' was placed before, so it isn't placed again.", activity.ItemId.SanitizeLogValue());

            activity.Status = ActivityStatus.AwaitingCustomerAnswer;
            activity.Put(new AutomatedVoiceCallDial
            {
                DialedUtc = _clock.UtcNow,
            });

            return null;
        }

        var reason = await _describer.DescribeAsync(confirmation.Decision, cancellationToken);

        throw confirmation.Decision.GetRetryUtc() is DateTime retryUtc
            ? new OmnichannelActivityDeferredException(retryUtc, reason)
            : new OmnichannelActivityRefusedException(
                confirmation.Decision.ReasonCode == OutboundReasonCodes.NumberNotInService
                    ? OmnichannelConstants.TerminalReasons.NumberNotInService
                    : confirmation.Decision.ReasonCode,
                reason);
    }

    private static PhoneNumber ToNumber(string value)
        => PhoneNumber.TryFromE164(value?.Trim(), out var number) ? number : default;
}
