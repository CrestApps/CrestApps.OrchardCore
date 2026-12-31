using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// A telephony provider that controls calls through the Telnyx Call Control (Voice API). All call control
/// happens server-side over REST; the browser soft phone carries the audio itself over the Telnyx
/// SIP-over-WebSocket registrar, so hold and mute are handled by the browser media adapter and are reported
/// optimistically here.
/// </summary>
public sealed partial class TelnyxTelephonyProvider :
    ITelephonyProvider,
    ITelephonyCallControlProvider,
    ITelephonyInboundCallProvider,
    ITelephonyHoldProvider,
    ITelephonyMuteProvider,
    ITelephonyTransferProvider,
    ITelephonyAttendedTransferProvider,
    ITelephonyConsultTransferProvider,
    ITelephonyConferenceProvider,
    ITelephonyDtmfProvider,
    ITelephonyVoicemailProvider,
    ITelephonyExtensionDialProvider,
    ITelephonyAudioProvider,
    ITelephonySoftPhoneCredentialsProvider,
    ITelephonyCallStateProvider
{
    // The ring times Telnyx accepts for timeout_secs on a dial.
    private const int TelnyxMinimumRingTimeoutSeconds = 5;
    private const int TelnyxMaximumRingTimeoutSeconds = 600;

    // Telnyx accepts any analysis time; a second is too little to hear a greeting, and past a minute the call has long
    // been decided by the person hanging up.
    private const int TelnyxMinimumAnsweringMachineDetectionSeconds = 1;
    private const int TelnyxMaximumAnsweringMachineDetectionSeconds = 60;

    private readonly TelnyxApiClient _apiClient;
    private readonly ITelnyxAgentCredentialStore _credentialStore;
    private readonly ITelnyxAgentEndpointResolver _agentEndpointResolver;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly TelnyxOptions _options;
    private readonly TelnyxTransferCommands _transfers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelnyxTelephonyProvider"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="credentialStore">The store that maps a user to their live browser SIP registration.</param>
    /// <param name="clock">The clock used to stamp call times.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="telnyxOptions">The active Telnyx settings resolved for the tenant shell.</param>
    /// <param name="interactionStore">The call history a colleague handed a call is recorded in.</param>
    /// <param name="noiseSuppression">Starts noise suppression on a colleague's leg handed a call.</param>
    public TelnyxTelephonyProvider(
        TelnyxApiClient apiClient,
        ITelnyxAgentCredentialStore credentialStore,
        ITelnyxAgentEndpointResolver agentEndpointResolver,
        IClock clock,
        ILogger<TelnyxTelephonyProvider> logger,
        IStringLocalizer<TelnyxTelephonyProvider> stringLocalizer,
        IOptionsMonitor<TelnyxOptions> telnyxOptions,
        ITelephonyInteractionStore interactionStore = null,
        ITelnyxNoiseSuppressionService noiseSuppression = null)
    {
        _apiClient = apiClient;
        _credentialStore = credentialStore;
        _agentEndpointResolver = agentEndpointResolver;
        _clock = clock;
        _logger = logger;
        _options = telnyxOptions.CurrentValue;
        _transfers = new TelnyxTransferCommands(apiClient, _options, interactionStore, clock, logger, noiseSuppression);
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public LocalizedString Name => S["Telnyx"];

    /// <inheritdoc/>
    public TelephonyCapabilities Capabilities
        => TelephonyCapabilities.Dial |
            TelephonyCapabilities.Hangup |
            TelephonyCapabilities.Hold |
            TelephonyCapabilities.Resume |
            TelephonyCapabilities.Mute |
            TelephonyCapabilities.Transfer |
            TelephonyCapabilities.AttendedTransfer |
            TelephonyCapabilities.Merge |
            TelephonyCapabilities.SendDigits |
            TelephonyCapabilities.Voicemail |
            TelephonyCapabilities.ReceiveCalls |
            TelephonyCapabilities.ExtensionDial |
            TelephonyCapabilities.ExtensionConference |
            TelephonyCapabilities.BridgedDial;

    /// <inheritdoc/>
    public TelephonyAudioCapabilities AudioCapabilities => TelephonyAudioCapabilities.Browser;

    /// <inheritdoc/>
    public TelephonyAudioMode ConfiguredAudioMode => TelephonyAudioMode.Browser;

    /// <inheritdoc/>
    public string BrowserMediaAdapterName => TelnyxConstants.BrowserMediaAdapterName;

    /// <inheritdoc/>
    public Task<TelephonyClientCredentials> GetClientCredentialsAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            return Task.FromResult<TelephonyClientCredentials>(null);
        }

        // The browser logs in to Telnyx's WebRTC gateway with a short-lived credential minted by the
        // soft-phone registration endpoint, so the client credentials only need to declare that Telnyx
        // delivers browser audio through the Telnyx WebRTC SDK adapter. The audio fields are set explicitly
        // because the registration endpoint reads the provider's raw credentials without the enrichment the
        // SignalR credential path applies.
        return Task.FromResult(new TelephonyClientCredentials
        {
            ProviderName = TelnyxConstants.ProviderTechnicalName,
            AudioCapabilities = TelephonyAudioCapabilities.Browser,
            AudioMode = TelephonyAudioMode.Browser,
            BrowserMediaAdapterName = TelnyxConstants.BrowserMediaAdapterName,
            Settings = new Dictionary<string, string>(),
        });
    }

    /// <inheritdoc/>
    public async Task<TelephonyResult> DialAsync(DialRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.To))
        {
            return TelephonyResult.Failed(S["A destination phone number is required to place a call."].Value);
        }

        if (!_options.IsConfigured)
        {
            return NotConfigured();
        }

        var callerId = string.IsNullOrWhiteSpace(request.From) ? _options.DefaultOutboundCallerId : request.From;

        // A number dialed on the soft phone's keypad, which names the credential the phone is registered on: ring that
        // phone and connect it to the number here, or tell the phone to dial it itself.
        var softPhoneCredentialId = TryGetMetadataValue(request.Metadata, TelephonyConstants.RequestMetadata.SoftPhoneCredentialId);

        if (softPhoneCredentialId is not null)
        {
            return await DialThroughSoftPhoneAsync(request, callerId, softPhoneCredentialId, cancellationToken);
        }

        // When the caller has a live browser soft-phone registration, ring their browser first and let the
        // webhook orchestration dial the destination and bridge the two legs, so the agent hears the call in
        // the browser. Without a registration (for example an external-device provider), fall back to placing
        // the destination leg directly.
        var agentEndpoint = await ResolveBrowserAgentEndpointAsync(request, cancellationToken);

        if (agentEndpoint is not null)
        {
            return await DialBrowserBridgeAsync(request, callerId, agentEndpoint, cancellationToken);
        }

        var body = new Dictionary<string, object>
        {
            ["connection_id"] = _options.ConnectionId,
            ["to"] = request.To,
        };

        if (!string.IsNullOrWhiteSpace(callerId))
        {
            body["from"] = callerId;
        }

        if (!string.IsNullOrWhiteSpace(_options.OutboundVoiceProfileId))
        {
            body["outbound_voice_profile_id"] = _options.OutboundVoiceProfileId;
        }

        // A dialer call screened for answering machines: Telnyx reports who answered in its own event a few seconds
        // after the answer, and the agent is connected only when that says a person did.
        if (AnsweringMachineDetectionMode(request.Metadata) is { } detection)
        {
            body["answering_machine_detection"] = detection;

            // The person who answers hears silence while Telnyx listens. Bounded, a call it is still unsure about
            // ends in not_sure, which connects the agent, rather than in up to thirty seconds of dead air.
            if (AnsweringMachineDetectionTimeoutMilliseconds(request.Metadata) is { } analysisMilliseconds)
            {
                body["answering_machine_detection_config"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["total_analysis_time_millis"] = analysisMilliseconds,
                };
            }
        }

        // A dialer call says how long it rings before it is given up; without it Telnyx rings for its own default.
        if (RingTimeoutSeconds(request.Metadata) is { } ringTimeoutSeconds)
        {
            body["timeout_secs"] = ringTimeoutSeconds;
        }

        // Telnyx de-duplicates a repeated command by its command_id, so an idempotency key supplied by the
        // caller becomes the command id: a retried outbound POST after a lost response is then rejected as a
        // duplicate instead of placing a second call.
        if (request.Metadata?.TryGetValue(
            TelephonyConstants.RequestMetadata.IdempotencyKey,
            out var idempotencyKey) == true &&
            !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            body["command_id"] = idempotencyKey;
        }

        try
        {
            var originate = new TelnyxOriginateRequest();

            // The body is already in the provider's own shape, so it is carried through rather than unpacked
            // into named fields and packed again.
            foreach (var field in body)
            {
                originate.AdditionalFields[field.Key] = field.Value;
            }

            var response = await _apiClient.OriginateAsync(originate, cancellationToken);

            if (!response.Succeeded)
            {
                var payload = response.ErrorBody ?? string.Empty;

                _logger.LogError(
                    "Telnyx rejected a dial request with status code {StatusCode}. Response: {Response}",
                    response.StatusCode,
                    payload.SanitizeLogValue());

                if (IsOutcomeUnknown(response))
                {
                    return UnknownDial(response);
                }

                return TelephonyResult.Failed(S["Telnyx could not place the call."].Value);
            }

            var callControlId = response.CallControlId;

            var call = new TelephonyCall
            {
                CallId = callControlId,
                From = callerId,
                To = request.To,
                State = CallState.Connecting,
                Direction = CallDirection.Outbound,
                ProviderName = TelnyxConstants.ProviderTechnicalName,
                StartedUtc = _clock.UtcNow,
            };

            return TelephonyResult.Success(call);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            _logger.LogError(ex, "An error occurred while placing a Telnyx call.");

            return TelephonyResult.Unknown(S["Telnyx did not confirm whether the call was placed."].Value);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while preparing a Telnyx call.");

            return TelephonyResult.Failed(S["Telnyx could not place the call."].Value);
        }
    }

    /// <summary>
    /// The Telnyx detection mode a dial request asks for, or <see langword="null"/> when it asks for none.
    /// </summary>
    /// <param name="metadata">The dial request metadata.</param>
    public static string AnsweringMachineDetectionMode(IDictionary<string, string> metadata)
        => TryGetMetadataValue(metadata, TelephonyConstants.RequestMetadata.AnsweringMachineDetection)?.Trim().ToLowerInvariant() switch
        {
            "premium" => "premium",
            "standard" => "detect",
            _ => null,
        };

    /// <summary>
    /// The milliseconds a dial request lets Telnyx spend telling a person from a machine, or <see langword="null"/>
    /// when it sets no limit.
    /// </summary>
    /// <param name="metadata">The dial request metadata.</param>
    public static int? AnsweringMachineDetectionTimeoutMilliseconds(IDictionary<string, string> metadata)
        => int.TryParse(
            TryGetMetadataValue(metadata, TelephonyConstants.RequestMetadata.AnsweringMachineDetectionTimeoutSeconds),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var seconds) && seconds > 0
            ? Math.Clamp(seconds, TelnyxMinimumAnsweringMachineDetectionSeconds, TelnyxMaximumAnsweringMachineDetectionSeconds) * 1000
            : null;

    /// <summary>
    /// The seconds a dial request asks the call to ring, within what Telnyx accepts, or <see langword="null"/> when it
    /// asks for no particular ring time.
    /// </summary>
    /// <param name="metadata">The dial request metadata.</param>
    public static int? RingTimeoutSeconds(IDictionary<string, string> metadata)
        => int.TryParse(
            TryGetMetadataValue(metadata, TelephonyConstants.RequestMetadata.RingTimeoutSeconds),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var seconds) && seconds > 0
            ? Math.Clamp(seconds, TelnyxMinimumRingTimeoutSeconds, TelnyxMaximumRingTimeoutSeconds)
            : null;

    private async Task<string> ResolveBrowserAgentEndpointAsync(DialRequest request, CancellationToken cancellationToken)
    {
        if (request.Metadata is null ||
            !request.Metadata.TryGetValue(TelephonyConstants.RequestMetadata.SoftPhoneUserId, out var userId) ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var live = await _credentialStore.ListLiveByUserAsync(userId.Trim(), _clock.UtcNow, cancellationToken);
        var credential = live.Count > 0 ? live[0] : null;

        if (credential is null || string.IsNullOrWhiteSpace(credential.SipUsername))
        {
            return null;
        }

        var sipDomain = string.IsNullOrWhiteSpace(_options.SipDomain) ? TelnyxConstants.DefaultSipDomain : _options.SipDomain;

        return $"sip:{credential.SipUsername}@{sipDomain}";
    }

    private async Task<TelephonyResult> DialBrowserBridgeAsync(
        DialRequest request,
        string callerId,
        string agentEndpoint,
        CancellationToken cancellationToken,
        string voicemailRecipientUserId = null,
        int? ringTimeoutSeconds = null,
        string callerDisplayName = null)
    {
        // Ring the agent's browser endpoint. The destination and caller id travel in client_state so the
        // webhook orchestration can dial the destination once the browser answers and then bridge the legs.
        // For an internal extension call, the recipient's voicemail user id and a ring timeout also ride along
        // so an unanswered target can be sent to voicemail.
        var body = new Dictionary<string, object>
        {
            ["connection_id"] = _options.ConnectionId,
            ["to"] = agentEndpoint,
            ["client_state"] = new TelnyxOutboundBridgeState
            {
                Intent = TelnyxOutboundBridgeState.AgentLegIntent,
                Destination = request.To,
                CallerId = callerId,
                CallerDisplayName = callerDisplayName,
                VoicemailRecipientUserId = voicemailRecipientUserId,
                RingTimeoutSeconds = ringTimeoutSeconds,
                DialedByUserId = TryGetMetadataValue(request.Metadata, TelephonyConstants.RequestMetadata.SoftPhoneUserId),
            }.ToClientState(),
        };

        if (!string.IsNullOrWhiteSpace(callerId))
        {
            body["from"] = callerId;
        }

        if (request.Metadata?.TryGetValue(
            TelephonyConstants.RequestMetadata.IdempotencyKey,
            out var idempotencyKey) == true &&
            !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            body["command_id"] = idempotencyKey;
        }

        try
        {
            var originate = new TelnyxOriginateRequest();

            // The body is already in the provider's own shape, so it is carried through rather than unpacked
            // into named fields and packed again.
            foreach (var field in body)
            {
                originate.AdditionalFields[field.Key] = field.Value;
            }

            var response = await _apiClient.OriginateAsync(originate, cancellationToken);

            if (!response.Succeeded)
            {
                var payload = response.ErrorBody ?? string.Empty;

                _logger.LogError(
                    "Telnyx rejected an outbound-bridge agent leg with status code {StatusCode}. Response: {Response}",
                    response.StatusCode,
                    payload.SanitizeLogValue());

                if (IsOutcomeUnknown(response))
                {
                    return UnknownDial(response);
                }

                return TelephonyResult.Failed(S["Telnyx could not place the call."].Value);
            }

            var callControlId = response.CallControlId;

            // The soft phone tracks the agent leg: hanging it up ends the call, and Telnyx tears down the
            // bridged destination leg with it. The dialed number is shown as the destination, not the SIP uri.
            var call = new TelephonyCall
            {
                CallId = callControlId,
                From = callerId,
                To = request.To,
                State = CallState.Connecting,
                Direction = CallDirection.Outbound,
                ProviderName = TelnyxConstants.ProviderTechnicalName,
                StartedUtc = _clock.UtcNow,
            };

            return TelephonyResult.Success(call);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            _logger.LogError(ex, "An error occurred while placing a Telnyx outbound-bridge call.");

            return TelephonyResult.Unknown(S["Telnyx did not confirm whether the call was placed."].Value);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while preparing a Telnyx outbound-bridge call.");

            return TelephonyResult.Failed(S["Telnyx could not place the call."].Value);
        }
    }

    /// <inheritdoc/>
    public Task<TelephonyResult> HangupAsync(CallReference call, CancellationToken cancellationToken = default)
        => HasRequestFlag(call, TelephonyConstants.RequestMetadata.ConferenceLeave)
            ? LeaveConferenceAsync(call, cancellationToken)
            : HasRequestFlag(call, TelephonyConstants.RequestMetadata.ConferenceEnd)
                ? EndConferenceAsync(call, cancellationToken)
                : HasRequestFlag(call, TelephonyConstants.RequestMetadata.ConferenceParticipant)
                    ? HangupConferenceParticipantAsync(call, cancellationToken)
                    : HangupCallAsync(call, cancellationToken);

    private Task<TelephonyResult> HangupCallAsync(CallReference call, CancellationToken cancellationToken)
        => ExecuteActionAsync(call?.CallId, "hangup", body: null, () => BuildCall(call?.CallId, CallState.Disconnected, call?.Metadata), cancellationToken, succeedWhenMissing: true, succeedWhenEnded: true);

    /// <inheritdoc/>
    public Task<TelephonyResult> AnswerAsync(CallReference call, CancellationToken cancellationToken = default)
        => ExecuteActionAsync(call?.CallId, "answer", body: null, () => BuildCall(call?.CallId, CallState.Connected, call?.Metadata, CallDirection.Inbound), cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> RejectAsync(CallReference call, CancellationToken cancellationToken = default)
        => ExecuteActionAsync(
            call?.CallId,
            "reject",
            new Dictionary<string, object> { ["cause"] = "CALL_REJECTED" },
            () => BuildCall(call?.CallId, CallState.Disconnected, call?.Metadata, CallDirection.Inbound),
            cancellationToken,
            succeedWhenMissing: true,
            succeedWhenEnded: true);

    private static string TryGetMetadataString(IDictionary<string, object> metadata, string key)
        => metadata is not null &&
            metadata.TryGetValue(key, out var value) &&
            value is string text &&
            !string.IsNullOrWhiteSpace(text)
            ? text
            : null;

    // Hold, resume, mute, and unmute are executed by the browser media adapter (SIP re-INVITE and local track
    // toggling) because Telnyx delivers this call's audio to the browser, not to a server-side leg. The result
    // reports the target state so the soft phone drives the adapter; no Telnyx REST call is required.
    /// <inheritdoc/>
    public Task<TelephonyResult> HoldAsync(CallReference call, CancellationToken cancellationToken = default)
        => Task.FromResult(RequireCallId(call?.CallId, S["A call ID is required to hold the call."].Value)
            ?? TelephonyResult.Success(BuildCall(call?.CallId, CallState.OnHold, call?.Metadata, isOnHold: true)));

    /// <inheritdoc/>
    public Task<TelephonyResult> ResumeAsync(CallReference call, CancellationToken cancellationToken = default)
        => Task.FromResult(RequireCallId(call?.CallId, S["A call ID is required to resume the call."].Value)
            ?? TelephonyResult.Success(BuildCall(call?.CallId, CallState.Connected, call?.Metadata)));

    /// <inheritdoc/>
    public Task<TelephonyResult> MuteAsync(CallReference call, CancellationToken cancellationToken = default)
        => Task.FromResult(RequireCallId(call?.CallId, S["A call ID is required to mute the call."].Value)
            ?? TelephonyResult.Success(BuildCall(call?.CallId, CallState.Connected, call?.Metadata, isMuted: true)));

    /// <inheritdoc/>
    public Task<TelephonyResult> UnmuteAsync(CallReference call, CancellationToken cancellationToken = default)
        => Task.FromResult(RequireCallId(call?.CallId, S["A call ID is required to unmute the call."].Value)
            ?? TelephonyResult.Success(BuildCall(call?.CallId, CallState.Connected, call?.Metadata)));

    /// <inheritdoc/>
    public Task<TelephonyResult> SendDigitsAsync(SendDigitsRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Digits))
        {
            return Task.FromResult(TelephonyResult.Failed(S["Digits are required."].Value));
        }

        return SendDigitsCoreAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TelephonyResult> StartAttendedTransferAsync(TransferRequest request, CancellationToken cancellationToken = default)
        => TransferCoreAsync(request, cancellationToken);

    /// <inheritdoc/>
    public Task<TelephonyResult> TransferAsync(TransferRequest request, CancellationToken cancellationToken = default)
        => TransferCoreAsync(request, cancellationToken);

    private async Task<TelephonyResult> TransferCoreAsync(TransferRequest request, CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.To))
        {
            return TelephonyResult.Failed(S["A destination is required to transfer a call."].Value);
        }

        var destination = request.To;

        // An extension is not a number Telnyx can dial. The colleague is reached on the SIP address their browser is
        // registered on -- the same address an extension call rings -- and is unreachable while it has none.
        if (request.IsExtension)
        {
            destination = await ResolveUserSipEndpointAsync(request.TargetUserId, cancellationToken);

            if (destination is null)
            {
                return TelephonyResult.Failed(S["Extension {0} is not available right now.", request.To].Value);
            }
        }

        // A number dialed from the soft phone is carried on the agent's own leg; the party to move is the one it dialed.
        var bridge = _options.IsConfigured ? await FindBridgedDialAsync(request.CallId, cancellationToken) : null;

        if (bridge is not null)
        {
            return await TransferBridgedDialAsync(request, destination, bridge, cancellationToken);
        }

        var body = new Dictionary<string, object> { ["to"] = destination };

        if (!string.IsNullOrWhiteSpace(_options.DefaultOutboundCallerId))
        {
            body["from"] = _options.DefaultOutboundCallerId;
        }

        var state = request.Mode == TransferMode.Warm ? CallState.Connected : CallState.Disconnected;

        return await ExecuteActionAsync(
            request.CallId,
            "transfer",
            body,
            () => BuildCall(request.CallId, state, metadata: null),
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<TelephonyCallLookupResult> GetCallStateAsync(string callId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(callId))
        {
            return new TelephonyCallLookupResult
            {
                Succeeded = false,
                Error = S["A call ID is required to query the call state."].Value,
            };
        }

        if (!_options.IsConfigured)
        {
            return new TelephonyCallLookupResult
            {
                Succeeded = false,
                Error = NotConfigured().Error,
            };
        }

        try
        {
            var (response, data) = await _apiClient.GetCallAsync(callId, cancellationToken);

            // A call Telnyx no longer knows is a call that is over. Telnyx says so with a 404, or -- for a call control id
            // older than the call it named -- a 422 (90015 invalid id, 90018 already ended). Read as "could not query",
            // the interaction behind it was retried every minute for as long as it existed and never settled: the agent
            // it belonged to stayed on a call that had ended, and the sweep logged an error for it on every pass.
            if (response.StatusCode == HttpStatusCode.NotFound ||
                TelnyxApiErrors.IsInvalidCallControlId(response) ||
                TelnyxApiErrors.IsCallAlreadyEnded(response))
            {
                return new TelephonyCallLookupResult
                {
                    Succeeded = true,
                    Found = false,
                };
            }

            if (!response.Succeeded)
            {
                _logger.LogError("Telnyx rejected a call-state lookup for call {CallId} with status code {StatusCode}.", callId.SanitizeLogValue(), response.StatusCode);

                return new TelephonyCallLookupResult
                {
                    Succeeded = false,
                    Error = S["Telnyx could not query the call state."].Value,
                };
            }

            var isAlive = data is not null &&
                data.Value.TryGetProperty("data", out var callData) &&
                callData.ValueKind == JsonValueKind.Object &&
                callData.TryGetProperty("is_alive", out var aliveElement) &&
                aliveElement.ValueKind == JsonValueKind.True;

            var call = BuildCall(callId, isAlive ? CallState.Connected : CallState.Disconnected, metadata: null);

            return new TelephonyCallLookupResult
            {
                Succeeded = true,
                Found = true,
                Call = call,
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while querying the Telnyx call state for call {CallId}.", callId.SanitizeLogValue());

            return new TelephonyCallLookupResult
            {
                Succeeded = false,
                Error = S["Telnyx could not query the call state."].Value,
            };
        }
    }

    private async Task<TelephonyResult> ExecuteActionAsync(
        string callId,
        string action,
        IDictionary<string, object> body,
        Func<TelephonyCall> onSuccess,
        CancellationToken cancellationToken,
        bool succeedWhenMissing = false,
        bool succeedWhenEnded = false,
        bool refusalIsHandledByCaller = false)
    {
        if (string.IsNullOrWhiteSpace(callId))
        {
            return TelephonyResult.Failed(S["A call identifier is required."].Value);
        }

        if (!_options.IsConfigured)
        {
            return NotConfigured();
        }

        try
        {
            var response = await _apiClient.PostCallActionAsync(callId, action, body, cancellationToken);

            if (!response.Succeeded)
            {
                if (succeedWhenMissing && response.StatusCode == HttpStatusCode.NotFound)
                {
                    return TelephonyResult.Success(onSuccess?.Invoke());
                }

                // Ending a call that is already over has done what it was asked. A bridged call is ended when either
                // leg hangs up, so this is the ordinary answer for the leg the other party's hangup took down.
                if (succeedWhenEnded && TelnyxApiErrors.IsCallAlreadyEnded(response))
                {
                    if (_logger.IsEnabled(LogLevel.Debug))
                    {
                        _logger.LogDebug("Telnyx call {CallId} had already ended, so the '{Action}' request had nothing left to do.", callId.SanitizeLogValue(), action);
                    }

                    return TelephonyResult.Success(onSuccess?.Invoke());
                }

                var payload = response.ErrorBody ?? string.Empty;

                // The caller checks what the refusal means and logs it only when it is a failure.
                if (refusalIsHandledByCaller)
                {
                    if (_logger.IsEnabled(LogLevel.Debug))
                    {
                        _logger.LogDebug(
                            "Telnyx refused the '{Action}' request for call {CallId} with status code {StatusCode}. Response: {Response}",
                            action,
                            callId.SanitizeLogValue(),
                            response.StatusCode,
                            payload.SanitizeLogValue());
                    }

                    return TelephonyResult.Failed(S["Telnyx could not complete the requested operation."].Value);
                }

                _logger.LogError(
                    "Telnyx rejected the '{Action}' request for call {CallId} with status code {StatusCode}. Response: {Response}",
                    action,
                    callId.SanitizeLogValue(),
                    response.StatusCode,
                    payload.SanitizeLogValue());

                return TelephonyResult.Failed(S["Telnyx could not complete the requested operation."].Value);
            }

            return TelephonyResult.Success(onSuccess?.Invoke());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while performing the Telnyx '{Action}' operation.", action);

            return TelephonyResult.Failed(S["Telnyx could not complete the requested operation."].Value);
        }
    }

    // Whether Telnyx may have placed the call it was asked for although it did not say so. Read as a refusal, the call is
    // placed a second time: a soft phone whose dial was refused dials the number itself.
    private static bool IsOutcomeUnknown(TelnyxApiResult response)
        => response.Unanswered || (response.StatusCode is { } statusCode && TelephonyProviderResponse.IsAmbiguousStatusCode(statusCode));

    // The code tells the Contact Center, which counts a dial without any answer as failed, from a status that doesn't tell.
    private TelephonyResult UnknownDial(TelnyxApiResult response)
        => new()
        {
            Succeeded = false,
            OutcomeUnknown = true,
            Error = S["Telnyx did not confirm whether the call was placed."].Value,
            ErrorCode = response.Unanswered ? TelnyxConstants.UnansweredDialErrorCode : null,
        };

    private static TelephonyResult RequireCallId(string callId, string message)
        => string.IsNullOrWhiteSpace(callId) ? TelephonyResult.Failed(message) : null;

    private TelephonyResult NotConfigured()
        => TelephonyResult.Failed(S["The Telnyx provider is not enabled or fully configured."].Value);

    private static TelephonyCall BuildCall(
        string callId,
        CallState state,
        IDictionary<string, object> metadata = null,
        CallDirection direction = CallDirection.Outbound,
        bool isMuted = false,
        bool isOnHold = false)
        => new()
        {
            CallId = callId,
            State = state,
            IsMuted = isMuted,
            IsOnHold = isOnHold,
            Direction = direction,
            ProviderName = TelnyxConstants.ProviderTechnicalName,
            Metadata = metadata is null
                ? new Dictionary<string, object>()
                : new Dictionary<string, object>(metadata, StringComparer.OrdinalIgnoreCase),
        };



}
