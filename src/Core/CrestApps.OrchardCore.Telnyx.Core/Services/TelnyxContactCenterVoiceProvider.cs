using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// Exposes Telnyx as a Contact Center voice provider. Telnyx delivers calls server-side and the platform
/// bridges the live call to the agent's browser SIP endpoint, so the provider uses the
/// <see cref="VoiceProviderDeliveryModel.ServerSideAcd"/> delivery model.
/// </summary>
public sealed partial class TelnyxContactCenterVoiceProvider :
    IContactCenterVoiceProvider,
    IContactCenterVoiceCallControlProvider,
    IContactCenterVoiceAgentPreDialProvider,
    IContactCenterVoiceTransferProvider,
    IContactCenterVoiceRecordingProvider
{
    private readonly ITelephonyProviderResolver _telephonyResolver;
    private readonly IContactCenterFeatureWorkManager _workManager;
    private readonly ITelnyxAgentCredentialStore _credentialStore;
    private readonly ITelnyxAgentEndpointResolver _agentEndpointResolver;
    private readonly TelnyxApiClient _apiClient;
    private readonly IClock _clock;
    private readonly ILogger<TelnyxContactCenterVoiceProvider> _logger;
    private readonly TelnyxOptions _options;
    private readonly ITelnyxNoiseSuppressionService _noiseSuppression;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelnyxContactCenterVoiceProvider"/> class.
    /// </summary>
    public TelnyxContactCenterVoiceProvider(
        ITelephonyProviderResolver telephonyResolver,
        IContactCenterFeatureWorkManager workManager,
        ITelnyxAgentCredentialStore credentialStore,
        ITelnyxAgentEndpointResolver agentEndpointResolver,
        TelnyxApiClient apiClient,
        IClock clock,
        ILogger<TelnyxContactCenterVoiceProvider> logger,
        IOptionsMonitor<TelnyxOptions> telnyxOptions,
        IStringLocalizer<TelnyxContactCenterVoiceProvider> stringLocalizer,
        ITelnyxNoiseSuppressionService noiseSuppression = null)
    {
        _telephonyResolver = telephonyResolver;
        _workManager = workManager;
        _credentialStore = credentialStore;
        _agentEndpointResolver = agentEndpointResolver;
        _apiClient = apiClient;
        _clock = clock;
        _logger = logger;
        _options = telnyxOptions.CurrentValue;
        _noiseSuppression = noiseSuppression;
        Name = stringLocalizer["Telnyx"];
    }

    /// <inheritdoc/>
    public string TechnicalName => TelnyxConstants.ProviderTechnicalName;

    /// <inheritdoc/>
    public LocalizedString Name { get; }

    /// <inheritdoc/>
    public ContactCenterVoiceProviderCapabilities Capabilities
        => ContactCenterVoiceProviderCapabilities.DialerDial |
            ContactCenterVoiceProviderCapabilities.AgentConnect |
            ContactCenterVoiceProviderCapabilities.CallTransfer |
            ContactCenterVoiceProviderCapabilities.Recording |
            // A supervisor listens, coaches or joins through a conference the call is moved into (see .Monitoring.cs).
            ContactCenterVoiceProviderCapabilities.Monitor |
            ContactCenterVoiceProviderCapabilities.Whisper |
            ContactCenterVoiceProviderCapabilities.Barge |
            // The outbound-bridge orchestration stops the caller's playback once it has bridged the agent in.
            ContactCenterVoiceProviderCapabilities.HoldMusicStopsOnAgentBridge |
            // A transfer that asks for it marks the leg it rings, whose answer or hang-up the webhook reports.
            ContactCenterVoiceProviderCapabilities.TransferOutcomeReporting;

    /// <inheritdoc/>
    public VoiceProviderDeliveryModel DeliveryModel => VoiceProviderDeliveryModel.ServerSideAcd;

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> DialAsync(ContactCenterDialRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var workLease = _workManager.TryEnter(TelnyxConstants.ContactCenterVoiceWorkPartition);

        if (workLease is null)
        {
            return Failure("feature_quiescing", "The Telnyx Contact Center voice provider is temporarily unavailable.");
        }

        var provider = await _telephonyResolver.GetAsync(TelnyxConstants.ProviderTechnicalName);

        if (provider is null)
        {
            return Failure("provider_unavailable", "The Telnyx telephony provider is not configured.");
        }

        if (!provider.Capabilities.HasFlag(TelephonyCapabilities.Dial) ||
            provider is not ITelephonyCallControlProvider callControlProvider)
        {
            return Failure("provider_unavailable", "The Telnyx telephony provider cannot place outbound calls.");
        }

        var result = await callControlProvider.DialAsync(new DialRequest
        {
            To = request.Destination,
            From = request.CallerId,
            Metadata = request.Metadata,
        }, cancellationToken);

        if (!result.Succeeded)
        {
            // A dial that Telnyx didn't answer counts as failed, as before and by the maintainer's decision: the agent and the
            // record are released at once, and the customer can be called a second time when Telnyx did place the call. The
            // soft phone, which reads the telephony result itself, says that the outcome is unknown and doesn't dial again.
            var outcomeUnknown = result.OutcomeUnknown && result.ErrorCode != TelnyxConstants.UnansweredDialErrorCode;

            return new ContactCenterVoiceProviderResult
            {
                Succeeded = false,
                OutcomeUnknown = outcomeUnknown,
                ErrorCode = outcomeUnknown ? "dial_outcome_unknown" : "dial_failed",
                ErrorMessage = result.Error,
                ProviderName = TechnicalName,
            };
        }

        var dialed = new ContactCenterVoiceProviderResult
        {
            Succeeded = true,
            ProviderCallId = result.Call?.CallId,
            ProviderName = TechnicalName,
        };

        // Told back so the platform holds the agent until the answer says a person picked up. A call nobody asked to
        // screen must not be held, or the agent would wait for a verdict that never comes.
        if (TelnyxTelephonyProvider.AnsweringMachineDetectionMode(request.Metadata) is not null)
        {
            dialed.Metadata[ContactCenterConstants.TelephonyMetadata.AnswerDetectionRequested] = bool.TrueString;
        }

        return dialed;
    }

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> ConnectToAgentAsync(ContactCenterConnectRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var workLease = _workManager.TryEnter(TelnyxConstants.ContactCenterVoiceWorkPartition);

        if (workLease is null)
        {
            return Failure("feature_quiescing", "The Telnyx Contact Center voice provider is temporarily unavailable.");
        }

        if (string.IsNullOrWhiteSpace(request.ProviderCallId))
        {
            return Failure("caller_call_missing", "A Telnyx caller call id is required to connect the caller to the agent.");
        }

        if (!_options.IsConfigured)
        {
            return Failure("provider_unavailable", "The Telnyx telephony provider is not configured.");
        }

        if (!string.IsNullOrWhiteSpace(request.PreDialedAgentLegId))
        {
            // The agent's browser was rung while the offer was ringing; ringing it again would put a second leg in
            // the agent's ear. Only the caller has to be readied here.
            return await ConnectPreDialedAgentAsync(request, cancellationToken);
        }

        var agentEndpoint = await ResolveAgentEndpointAsync(request, cancellationToken);

        if (string.IsNullOrWhiteSpace(agentEndpoint))
        {
            return Failure("agent_endpoint_missing", "The selected agent has no live Telnyx soft-phone registration to connect the caller to.");
        }

        try
        {
            var callerCallControlId = request.ProviderCallId.Trim();

            // Answer the inbound caller leg. Telnyx rejects a bridge whose legs are not yet answered ("call not
            // answered yet", code 90034), so the caller must be connected before the agent leg is bridged in. A
            // caller leg that is already answered simply fails here, which is ignored.
            //
            // It runs alongside the agent-leg origination rather than before it. The bridge waits for the agent's
            // browser to answer, a second or more after the invite, and the caller's answer returns long before
            // that, so nothing depends on the order; doing them one after the other only added the answer's round
            // trip to the time the agent waited after clicking Answer.
            //
            // An outbound call the customer picked up is already answered, and Telnyx refuses to answer a leg it placed
            // (422 "Can not issue an answer command on an outbound call"), so nothing is asked of it.
            var answerTask = request.CallerAnswered
                ? null
                : _apiClient.AnswerAsync(callerCallControlId, cancellationToken: cancellationToken);

            // Originate the agent leg to the agent's registered browser SIP endpoint. The browser auto-answers
            // the invite; when its call.answered webhook arrives, the outbound-bridge orchestration bridges it
            // to the caller leg carried in client_state. Bridging is deferred to then because Telnyx requires
            // both legs to be answered first.
            var ringUserId = string.IsNullOrWhiteSpace(request.AgentUserId) ? null : request.AgentUserId.Trim();
            var standbyReservationId = string.IsNullOrWhiteSpace(request.StandbyReservationId) ? null : request.StandbyReservationId.Trim();
            var originate = new TelnyxOriginateRequest
            {
                ConnectionId = _options.ConnectionId,
                To = agentEndpoint,
                From = _options.DefaultOutboundCallerId,
                ClientState = new TelnyxOutboundBridgeState
                {
                    Intent = TelnyxOutboundBridgeState.ContactCenterAgentLegIntent,
                    PeerCallControlId = callerCallControlId,

                    // Named so a leg refused as unavailable can ring the agent again where their phone moved to.
                    RingUserId = ringUserId,

                    // Kept so a leg rung again carries the same standby tag as the first.
                    ReservationId = standbyReservationId,
                }.ToClientStateJson(),

                // Telnyx accepts a ring window of five seconds to ten minutes.
                TimeoutSeconds = request.AgentLegTimeoutSeconds > 0 ? Math.Clamp(request.AgentLegTimeoutSeconds, 5, 600) : null,
            };

            // An agent claimed for an answered over-dialed call is not offered it: their phone, standing by for the
            // campaign, answers a leg tagged with the claim and their own user at once, rather than waiting for the
            // platform's push about the claim, which can arrive after the invite.
            var standbyHeaders = TelnyxStandbyAnswerHeaders.Create(standbyReservationId, ringUserId);

            if (standbyHeaders is not null)
            {
                originate.AdditionalFields["custom_headers"] = standbyHeaders;
            }

            var originateTask = _apiClient.OriginateAsync(originate, cancellationToken);

            var answerResult = answerTask is null ? null : await answerTask;

            if (answerResult is { Succeeded: false })
            {
                _logger.LogWarning(
                    "Telnyx returned {StatusCode} answering the caller leg before an agent bridge (it may already be answered).",
                    answerResult.StatusCode);
            }

            var originateResult = await originateTask;

            if (!originateResult.Succeeded)
            {
                _logger.LogError(
                    "Telnyx rejected an agent-leg origination with status code {StatusCode}. Response: {Response}",
                    originateResult.StatusCode,
                    originateResult.ErrorBody.SanitizeLogValue());

                return Failure("agent_connect_failed", "The Telnyx agent leg could not be originated.");
            }

            var agentCallControlId = originateResult.CallControlId;

            if (string.IsNullOrWhiteSpace(agentCallControlId))
            {
                return Failure("agent_connect_failed", "Telnyx did not return an agent call control id.");
            }

            return new ContactCenterVoiceProviderResult
            {
                Succeeded = true,
                ProviderName = TechnicalName,
                ProviderCallId = callerCallControlId,
                ProviderLegId = agentCallControlId,

                // Telnyx accepted the invite for delivery; the agent's browser has not answered it yet. The leg
                // is answered only when its call.answered webhook arrives, which is also what triggers the
                // bridge, so reporting it as dialing keeps the topology honest until then.
                ProviderLegState = VoiceCallState.Dialing,
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while connecting a Telnyx caller to an agent.");

            return new ContactCenterVoiceProviderResult
            {
                Succeeded = false,
                ProviderName = TechnicalName,
                ProviderCallId = request.ProviderCallId,
                ErrorCode = "agent_connect_failed",
                ErrorMessage = "The Telnyx caller-to-agent bridge could not be completed.",
                OutcomeUnknown = true,
            };
        }
    }

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> TransferAsync(ContactCenterVoiceTransferRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var workLease = _workManager.TryEnter(TelnyxConstants.ContactCenterVoiceWorkPartition);

        if (workLease is null)
        {
            return Failure("feature_quiescing", "The Telnyx Contact Center voice provider is temporarily unavailable.");
        }

        if (string.IsNullOrWhiteSpace(request.ProviderCallId) || string.IsNullOrWhiteSpace(request.Target))
        {
            return Failure("transfer_invalid", "A call id and destination are required to transfer the call.");
        }

        if (!_options.IsConfigured)
        {
            return Failure("provider_unavailable", "The Telnyx telephony provider is not configured.");
        }

        try
        {
            // The caller identity the destination sees: the request's (a caller sent on from a phone menu is shown as
            // the line they dialled), else the tenant's outbound caller id.
            // A transfer that must know whether it worked marks the leg it rings: Telnyx sends call.hangup for that
            // leg when the transfer fails and leaves the caller's leg up, and the mark is how that hang-up is traced
            // back to the caller.
            var targetLegState = ReportsOutcome(request)
                ? TelnyxCallFlowClientState.ForTransferLeg(request.InteractionId).ToJson()
                : null;

            var result = await _apiClient.TransferAsync(
                request.ProviderCallId.Trim(),
                request.Target,
                string.IsNullOrWhiteSpace(request.CallerId) ? _options.DefaultOutboundCallerId : request.CallerId.Trim(),
                cancellationToken: cancellationToken,
                targetLegClientState: targetLegState);

            if (!result.Succeeded)
            {
                _logger.LogError(
                    "Telnyx rejected a Contact Center transfer with status code {StatusCode}. Response: {Response}",
                    result.StatusCode,
                    result.ErrorBody.SanitizeLogValue());

                return Failure("transfer_failed", "The Telnyx call could not be transferred.");
            }

            return new ContactCenterVoiceProviderResult
            {
                Succeeded = true,
                ProviderName = TechnicalName,
                ProviderCallId = request.ProviderCallId.Trim(),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while transferring a Telnyx Contact Center call.");

            return Failure("transfer_failed", "The Telnyx call could not be transferred.");
        }
    }

    private async Task<string> ResolveAgentEndpointAsync(ContactCenterConnectRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.AgentEndpoint))
        {
            return request.AgentEndpoint.Trim();
        }

        if (string.IsNullOrWhiteSpace(request.AgentUserId))
        {
            return null;
        }

        // One resolver for every path that dials an agent. Taking the first live credential here took the newest
        // issued one, which is not necessarily the one the browser is registered on, and dialling the wrong one
        // came back SIP 486 with the agent's phone sitting idle.
        return await _agentEndpointResolver.ResolveAsync(request.AgentUserId, cancellationToken);
    }


    private static bool ReportsOutcome(ContactCenterVoiceTransferRequest request)
        => !string.IsNullOrWhiteSpace(request.InteractionId) &&
            request.Metadata is not null &&
            request.Metadata.TryGetValue(ContactCenterConstants.TransferMetadata.ReportOutcome, out var value) &&
            bool.TryParse(value, out var reports) &&
            reports;

    // One shape, on the result type. This stays as a local name so every call site reads the same.
    private static ContactCenterVoiceProviderResult Failure(string errorCode, string errorMessage)
        => ContactCenterVoiceProviderResult.Failure(TelnyxConstants.ProviderTechnicalName, errorCode, errorMessage);
}
