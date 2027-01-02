using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The simulated carrier as the application sees it: one telephony provider and one Contact Center voice provider, with the
/// contracts the real ones implement.
/// </summary>
public sealed class SimulatedVoiceProvider :
    ITelephonyProvider,
    ITelephonyCallControlProvider,
    ITelephonyCallStateProvider,
    ITelephonyInboundCallProvider,
    ITelephonyHoldProvider,
    IContactCenterVoiceProvider,
    IContactCenterVoiceCallControlProvider,
    IContactCenterVoiceAgentLegReleaseProvider,
    IContactCenterVoiceAgentPreDialProvider,
    IContactCenterVoiceCallerParkProvider,
    IContactCenterVoiceTransferProvider,
    IContactCenterVoiceCommandReconciler,
    IAgentPhoneStatusProvider,
    IQueueTreatmentProvider,
    IDefaultCallerIdProvider
{
    /// <summary>
    /// The provider's technical name.
    /// </summary>
    public const string ProviderName = "Simulated";

    /// <summary>
    /// The number the site calls from and is called at.
    /// </summary>
    public const string OwnNumber = "+12125550199";

    private readonly SimulatedCarrier _carrier;
    private readonly OutboundLegs _outboundLegs;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulatedVoiceProvider"/> class.
    /// </summary>
    /// <param name="site">The simulated site, which has the carrier of this run.</param>
    /// <param name="outboundLegs">What uses up the permit of a leg, as every adapter does.</param>
    public SimulatedVoiceProvider(SimulatedSite site, OutboundLegs outboundLegs)
    {
        _carrier = site.Carrier;
        _outboundLegs = outboundLegs;
    }

    /// <inheritdoc/>
    public LocalizedString Name => new(ProviderName, ProviderName);

    /// <inheritdoc/>
    public string TechnicalName => ProviderName;

    /// <inheritdoc/>
    public VoiceProviderDeliveryModel DeliveryModel => VoiceProviderDeliveryModel.ServerSideAcd;

    /// <inheritdoc/>
    TelephonyCapabilities ITelephonyProvider.Capabilities
        => TelephonyCapabilities.Dial | TelephonyCapabilities.Hangup | TelephonyCapabilities.Hold | TelephonyCapabilities.Resume | TelephonyCapabilities.ReceiveCalls | TelephonyCapabilities.Transfer;

    /// <inheritdoc/>
    ContactCenterVoiceProviderCapabilities IContactCenterVoiceProvider.Capabilities
        => ContactCenterVoiceProviderCapabilities.DialerDial |
            ContactCenterVoiceProviderCapabilities.AgentConnect |
            ContactCenterVoiceProviderCapabilities.CallTransfer |
            ContactCenterVoiceProviderCapabilities.HoldMusicStopsOnAgentBridge;

    /// <inheritdoc/>
    string IQueueTreatmentProvider.SpeechLanguage => "en-US";

    /// <inheritdoc/>
    public ValueTask<string> GetDefaultCallerIdAsync(CancellationToken cancellationToken = default)
        => ValueTask.FromResult(OwnNumber);

    /// <inheritdoc/>
    public async Task<TelephonyResult> DialAsync(DialRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (leg, refused, unknown) = await PlaceAsync(request.Leg, request.From, request.Metadata, commandId: null, activityId: null, LegKind.Customer, cancellationToken);

        if (leg is null)
        {
            return unknown ? TelephonyResult.Unknown(refused) : TelephonyResult.Failed(refused);
        }

        return TelephonyResult.Success(ToCall(leg));
    }

    /// <inheritdoc/>
    public Task<TelephonyResult> HangupAsync(CallReference call, CancellationToken cancellationToken = default)
        => RunAsync(() => RetryAsync(() => _carrier.HangUpAsync(call?.CallId)));

    /// <inheritdoc/>
    public Task<TelephonyResult> AnswerAsync(CallReference call, CancellationToken cancellationToken = default)
        => RunAsync(() => _carrier.AnswerAsync(call?.CallId));

    /// <inheritdoc/>
    public Task<TelephonyResult> RejectAsync(CallReference call, CancellationToken cancellationToken = default)
        => RunAsync(() => RetryAsync(() => _carrier.HangUpAsync(call?.CallId)));

    /// <inheritdoc/>
    public Task<TelephonyResult> HoldAsync(CallReference call, CancellationToken cancellationToken = default)
        => RunAsync(() => _carrier.PlayAsync(call?.CallId, "hold"));

    /// <inheritdoc/>
    public Task<TelephonyResult> ResumeAsync(CallReference call, CancellationToken cancellationToken = default)
        => RunAsync(() => _carrier.PlayAsync(call?.CallId, "resume"));

    /// <inheritdoc/>
    public Task<TelephonyCallLookupResult> GetCallStateAsync(string callId, CancellationToken cancellationToken = default)
    {
        if (!_carrier.IsReachable)
        {
            return Task.FromResult(new TelephonyCallLookupResult { Error = "The carrier is down." });
        }

        var leg = _carrier.Find(callId);

        return Task.FromResult(new TelephonyCallLookupResult
        {
            Succeeded = true,
            Found = leg is { IsLive: true },
            Call = leg is null ? null : ToCall(leg),
        });
    }

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> DialAsync(ContactCenterDialRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (leg, refused, _) = await PlaceAsync(request.Leg, request.CallerId, request.Metadata, request.CommandId, request.ActivityId, LegKind.Customer, cancellationToken);

        if (leg is null)
        {
            // As the Telnyx provider does, a dial nobody answered counts as failed.
            return Fail("dial_failed", refused, isUnknown: false);
        }

        var result = new ContactCenterVoiceProviderResult
        {
            Succeeded = true,
            ProviderName = ProviderName,
            ProviderCallId = leg.Id,
        };

        if (leg.DetectsMachines)
        {
            result.Metadata[ContactCenterConstants.TelephonyMetadata.AnswerDetectionRequested] = bool.TrueString;
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> ConnectToAgentAsync(ContactCenterConnectRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            if (!request.CallerAnswered && _carrier.Find(request.ProviderCallId) is { Kind: LegKind.Caller, IsLive: true, State: not LegState.Answered })
            {
                await _carrier.AnswerAsync(request.ProviderCallId);
            }

            if (!string.IsNullOrEmpty(request.PreDialedAgentLegId))
            {
                return Connected(request.ProviderCallId, request.PreDialedAgentLegId, VoiceCallState.Dialing);
            }

            var leg = await _carrier.RingAgentAsync(
                request.AgentUserId,
                request.ProviderCallId,
                reservationId: null,
                answersByItself: true,
                joinsOnAnswer: true,
                request.AgentLegTimeoutSeconds > 0 ? TimeSpan.FromSeconds(request.AgentLegTimeoutSeconds) : null,
                cancellationToken: cancellationToken);

            return Connected(request.ProviderCallId, leg.Id, VoiceCallState.Dialing);
        }
        catch (CarrierRefusedException exception)
        {
            return Fail("agent_connect_failed", exception.Message, isUnknown: false);
        }
        catch (CarrierUnreachableException exception)
        {
            return Fail("agent_connect_failed", exception.Message, isUnknown: true);
        }
    }

    /// <inheritdoc/>
    public Task ReleaseAgentLegAsync(string agentLegId, CancellationToken cancellationToken = default)
        => IgnoreAsync(() => RetryAsync(() => _carrier.HangUpAsync(agentLegId)));

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> PreDialAgentAsync(ContactCenterAgentPreDialRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            var leg = await _carrier.RingAgentAsync(
                request.AgentUserId,
                request.ProviderCallId,
                request.ReservationId,
                answersByItself: request.AnswerOnArrival,
                joinsOnAnswer: false,
                request.TimeoutSeconds > 0 ? TimeSpan.FromSeconds(request.TimeoutSeconds) : null,
                cancellationToken: cancellationToken);

            return Connected(request.ProviderCallId, leg.Id, VoiceCallState.Dialing);
        }
        catch (Exception exception) when (exception is CarrierRefusedException or CarrierUnreachableException)
        {
            return Fail("pre_dial_failed", exception.Message, isUnknown: false);
        }
    }

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> BridgePreDialedAgentAsync(string providerCallId, string agentLegId, CancellationToken cancellationToken = default)
    {
        try
        {
            await _carrier.JoinAsync(agentLegId, providerCallId);

            return Connected(providerCallId, agentLegId, VoiceCallState.Connected);
        }
        catch (Exception exception) when (exception is CarrierRefusedException or CarrierUnreachableException)
        {
            return Fail("bridge_failed", exception.Message, isUnknown: false);
        }
    }

    /// <inheritdoc/>
    public Task HangupPreDialedAgentAsync(string agentLegId, CancellationToken cancellationToken = default)
        => IgnoreAsync(() => RetryAsync(() => _carrier.HangUpAsync(agentLegId)));

    /// <inheritdoc/>
    public async Task<bool> ParkCallerAsync(string providerCallId, CancellationToken cancellationToken = default)
        => (await RunAsync(() => _carrier.ParkAsync(providerCallId))).Succeeded;

    /// <inheritdoc/>
    public async Task<ContactCenterVoiceProviderResult> TransferAsync(ContactCenterVoiceTransferRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (leg, refused, unknown) = await PlaceAsync(request.Leg, request.CallerId, request.Metadata, commandId: null, activityId: null, LegKind.Transfer, cancellationToken, request.ProviderCallId, ReportsOutcome(request) ? request.InteractionId : null);

        if (leg is null)
        {
            return Fail("transfer_failed", refused, unknown);
        }

        return new ContactCenterVoiceProviderResult
        {
            Succeeded = true,
            ProviderName = ProviderName,
            ProviderCallId = request.ProviderCallId,
            ProviderLegId = leg.Id,
        };
    }

    /// <inheritdoc/>
    public Task<ContactCenterVoiceCommandReconciliationResult> ReconcileCommandAsync(string commandId, CancellationToken cancellationToken = default)
    {
        if (!_carrier.IsReachable)
        {
            return Task.FromResult(new ContactCenterVoiceCommandReconciliationResult { Outcome = ContactCenterVoiceCommandReconciliationOutcome.Unknown });
        }

        var leg = _carrier.FindByCommand(commandId);

        return Task.FromResult(new ContactCenterVoiceCommandReconciliationResult
        {
            Outcome = leg is null ? ContactCenterVoiceCommandReconciliationOutcome.NotExecuted : ContactCenterVoiceCommandReconciliationOutcome.Confirmed,
            ProviderCallId = leg?.Id,
        });
    }

    /// <inheritdoc/>
    public Task<bool?> HasOpenPhoneAsync(string userId, CancellationToken cancellationToken = default)
        => Task.FromResult<bool?>(_carrier.GetPhone(userId).IsOnline);

    /// <inheritdoc/>
    public Task SpeakAsync(string providerCallId, string text, CancellationToken cancellationToken = default)
        => IgnoreAsync(() => _carrier.PlayAsync(providerCallId, "speech"));

    /// <inheritdoc/>
    public async Task StartHoldMusicAsync(string providerCallId, string mediaId, CancellationToken cancellationToken = default)
    {
        // Music can only be played to somebody who was answered, so a call that waits is answered first.
        if (_carrier.Find(providerCallId) is { Kind: LegKind.Caller, IsLive: true, State: not LegState.Answered })
        {
            await IgnoreAsync(() => _carrier.AnswerAsync(providerCallId));
        }

        await IgnoreAsync(() => _carrier.PlayAsync(providerCallId, "music"));
    }

    /// <inheritdoc/>
    public Task StopHoldMusicAsync(string providerCallId, CancellationToken cancellationToken = default)
        => IgnoreAsync(() => _carrier.PlayAsync(providerCallId, "silence"));

    /// <inheritdoc/>
    public Task StartRingbackAsync(string providerCallId, CancellationToken cancellationToken = default)
        => IgnoreAsync(() => _carrier.PlayAsync(providerCallId, "ringback"));

    /// <inheritdoc/>
    public Task EndWithMessageAsync(string providerCallId, string text, CancellationToken cancellationToken = default)
        => _carrier.EndWithMessageAsync(providerCallId, text);

    /// <inheritdoc/>
    public Task OfferChoiceAsync(string providerCallId, string text, string acceptKey, CancellationToken cancellationToken = default)
        => IgnoreAsync(() => _carrier.PlayAsync(providerCallId, "choice"));

    private async Task<(SimulatedLeg Leg, string Refused, bool IsUnknown)> PlaceAsync(
        OutboundLeg leg,
        string from,
        IDictionary<string, string> metadata,
        string commandId,
        string activityId,
        LegKind kind,
        CancellationToken cancellationToken,
        string transferredLegId = null,
        string interactionId = null)
    {
        if (leg is null || leg.IsInternal)
        {
            return (null, "A telephone number needs a permit.", false);
        }

        from ??= OwnNumber;

        if (await _outboundLegs.TryUseAsync(leg, ConsentChannels.Phone, from, cancellationToken) is { } problem)
        {
            return (null, $"The permit can't be used: {problem}.", false);
        }

        try
        {
            var call = new CarrierDial
            {
                Kind = kind,
                Number = leg.Endpoint,
                From = from,
                CommandId = commandId,
                DecisionId = leg.Permit.DecisionId,
                ActivityId = activityId,
                DetectsMachines = metadata is not null && metadata.ContainsKey(TelephonyConstants.RequestMetadata.AnsweringMachineDetection),
                RingLimit = metadata is not null &&
                    metadata.TryGetValue(TelephonyConstants.RequestMetadata.RingTimeoutSeconds, out var text) &&
                    int.TryParse(text, CultureInfo.InvariantCulture, out var seconds) ? TimeSpan.FromSeconds(seconds) : null,
            };

            var placed = kind == LegKind.Transfer
                ? await _carrier.TransferAsync(transferredLegId, call, interactionId, cancellationToken)
                : await _carrier.DialAsync(call, cancellationToken);

            await _outboundLegs.ReportAsync(leg, OutboundAttemptState.Accepted, placed.Id, cancellationToken);

            return (placed, null, false);
        }
        catch (CarrierRefusedException exception)
        {
            await _outboundLegs.ReportAsync(leg, OutboundAttemptState.NotAccepted, providerReference: null, cancellationToken);

            return (null, exception.Message, false);
        }
        catch (CarrierUnreachableException exception)
        {
            await _outboundLegs.ReportAsync(leg, OutboundAttemptState.Unknown, providerReference: null, cancellationToken);

            return (null, exception.Message, true);
        }
    }

    private static bool ReportsOutcome(ContactCenterVoiceTransferRequest request)
        => request.Metadata is not null &&
            request.Metadata.TryGetValue(ContactCenterConstants.TransferMetadata.ReportOutcome, out var value) &&
            bool.TryParse(value, out var reports) &&
            reports;

    private TelephonyCall ToCall(SimulatedLeg leg)
        => new()
        {
            CallId = leg.Id,
            ProviderName = ProviderName,
            From = leg.Kind == LegKind.Caller ? leg.Party : leg.OwnNumber,
            To = leg.Kind == LegKind.Caller ? leg.OwnNumber : leg.Party,
            Direction = leg.Kind == LegKind.Caller ? CallDirection.Inbound : CallDirection.Outbound,
            StartedUtc = leg.CreatedUtc,
            State = leg.State switch
            {
                LegState.Initiated => CallState.Connecting,
                LegState.Ringing => CallState.Ringing,
                LegState.Answered => CallState.Connected,
                _ => CallState.Disconnected,
            },
        };

    private static ContactCenterVoiceProviderResult Connected(string providerCallId, string agentLegId, VoiceCallState state)
        => new()
        {
            Succeeded = true,
            ProviderName = ProviderName,
            ProviderCallId = providerCallId,
            ProviderLegId = agentLegId,
            ProviderLegState = state,
        };

    private static ContactCenterVoiceProviderResult Fail(string code, string message, bool isUnknown)
        => new()
        {
            Succeeded = false,
            OutcomeUnknown = isUnknown,
            ProviderName = ProviderName,
            ErrorCode = code,
            ErrorMessage = message,
        };

    private static async Task<TelephonyResult> RunAsync(Func<Task> command)
    {
        try
        {
            await command();

            return TelephonyResult.Success();
        }
        catch (CarrierRefusedException exception)
        {
            return TelephonyResult.Failed(exception.Message);
        }
        catch (CarrierUnreachableException exception)
        {
            return TelephonyResult.Unknown(exception.Message);
        }
    }

    // As the client of a real carrier does with a request that is safe to send twice.
    private static async Task RetryAsync(Func<Task> command)
    {
        try
        {
            await command();
        }
        catch (CarrierUnreachableException)
        {
            await command();
        }
    }

    private static async Task IgnoreAsync(Func<Task> command)
        => await RunAsync(command);
}
