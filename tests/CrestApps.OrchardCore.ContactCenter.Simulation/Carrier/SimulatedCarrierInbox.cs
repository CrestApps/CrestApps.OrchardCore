using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What an adapter does with a message from its carrier: an agent's leg goes to the services that track it, everything else is
/// a voice event, and a call nobody knows that comes from outside is routed.
/// </summary>
public sealed class SimulatedCarrierInbox
{
    private readonly INormalizedVoiceEventIngestor _ingestor;
    private readonly IContactCenterAgentLegFailureService _agentLegs;
    private readonly IAgentPreDialCoordinator _preDial;
    private readonly IInboundVoiceEventSink _inbound;
    private readonly IExternalTransferOutcomeSink _transfers;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulatedCarrierInbox"/> class.
    /// </summary>
    /// <param name="ingestor">What projects voice events.</param>
    /// <param name="agentLegs">What tracks the legs of agents.</param>
    /// <param name="preDial">What tracks the legs rung ahead of a click.</param>
    /// <param name="inbound">What routes calls from outside.</param>
    /// <param name="transfers">What is told how a transfer went.</param>
    public SimulatedCarrierInbox(
        INormalizedVoiceEventIngestor ingestor,
        IContactCenterAgentLegFailureService agentLegs,
        IAgentPreDialCoordinator preDial,
        IInboundVoiceEventSink inbound,
        IExternalTransferOutcomeSink transfers)
    {
        _ingestor = ingestor;
        _agentLegs = agentLegs;
        _preDial = preDial;
        _inbound = inbound;
        _transfers = transfers;
    }

    /// <summary>
    /// Handles a message.
    /// </summary>
    /// <param name="notice">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task HandleAsync(CarrierNotice notice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notice);

        var leg = notice.Leg;

        if (leg.Kind == LegKind.Agent)
        {
            await HandleAgentLegAsync(notice, cancellationToken);
        }
        else if (leg.Kind == LegKind.Transfer)
        {
            await HandleTransferAsync(notice, cancellationToken);

            return;
        }

        var isHandled = await _ingestor.IngestAsync(new ProviderVoiceEvent
        {
            ProviderName = SimulatedVoiceProvider.ProviderName,
            ProviderCallId = leg.Id,
            State = GetState(notice),
            FromAddress = leg.Kind == LegKind.Caller ? leg.Party : leg.OwnNumber,
            ToAddress = leg.Kind == LegKind.Caller ? leg.OwnNumber : leg.Party,
            OccurredUtc = notice.AtUtc,
            IdempotencyKey = notice.Id,
            HangupCause = notice.Cause,
            AnswerClassification = notice.Verdict,
        }, cancellationToken);

        if (!isHandled && leg.Kind == LegKind.Caller && notice.State != LegState.Ended)
        {
            await _inbound.RouteAsync(new InboundVoiceEvent
            {
                ProviderName = SimulatedVoiceProvider.ProviderName,
                ProviderCallId = leg.Id,
                FromAddress = leg.Party,
                ToAddress = leg.OwnNumber,
                ReceivedUtc = notice.AtUtc,
            }, cancellationToken);
        }
    }

    private async Task HandleAgentLegAsync(CarrierNotice notice, CancellationToken cancellationToken)
    {
        var leg = notice.Leg;
        const string provider = SimulatedVoiceProvider.ProviderName;

        if (notice.State == LegState.Answered)
        {
            if (leg.ReservationId is not null)
            {
                await _preDial.OnAgentLegAnsweredAsync(provider, leg.ReservationId, leg.Id, cancellationToken);
            }
            else
            {
                await _agentLegs.RecordAnsweredAsync(provider, leg.PeerId, leg.Id, cancellationToken);
            }

            return;
        }

        if (notice.State != LegState.Ended)
        {
            return;
        }

        if (leg.ReservationId is not null)
        {
            if (leg.AnsweredUtc is null && notice.Cause == HangupCause.Rejected)
            {
                await _preDial.OnAgentPhoneUnreachableAsync(provider, leg.ReservationId, leg.Id, notice.Cause, cancellationToken);
            }
            else
            {
                await _preDial.OnAgentLegEndedAsync(provider, leg.ReservationId, leg.Id, notice.Cause, cancellationToken);
            }

            await _agentLegs.RecordEndedAsync(provider, leg.PeerId, leg.Id, notice.AtUtc, notice.Cause, cancellationToken);
        }
        else if (leg.AnsweredUtc is null)
        {
            await _agentLegs.FailAsync(provider, leg.PeerId, notice.Cause, cancellationToken);
        }
        else
        {
            await _agentLegs.RecordEndedAsync(provider, leg.PeerId, leg.Id, notice.AtUtc, notice.Cause, cancellationToken);
        }
    }

    // The leg of a transfer only says how the transfer went, and only when it was marked.
    private async Task HandleTransferAsync(CarrierNotice notice, CancellationToken cancellationToken)
    {
        if (notice.Leg.InteractionId is null || notice.Verdict is not null || notice.State is not (LegState.Answered or LegState.Ended))
        {
            return;
        }

        await _transfers.HandleAsync(new ExternalTransferOutcome
        {
            ProviderName = SimulatedVoiceProvider.ProviderName,
            InteractionId = notice.Leg.InteractionId,
            ProviderLegId = notice.Leg.Id,
            Answered = notice.State == LegState.Answered,
            CallerLeft = notice.Cause == HangupCause.Canceled,
            HangupCause = notice.Cause?.ToString(),
            DeliveryId = notice.Id,
        }, cancellationToken);
    }

    private static VoiceCallState GetState(CarrierNotice notice)
        => notice.State switch
        {
            LegState.Initiated => VoiceCallState.Dialing,
            LegState.Ringing => VoiceCallState.Ringing,
            LegState.Answered => VoiceCallState.Connected,
            _ => notice.Cause switch
            {
                HangupCause.Busy or HangupCause.Rejected => VoiceCallState.Rejected,
                HangupCause.NoAnswer => VoiceCallState.NoAnswer,
                HangupCause.Canceled => VoiceCallState.Canceled,
                HangupCause.NotInService => VoiceCallState.Failed,
                _ => VoiceCallState.Ended,
            },
        };
}
