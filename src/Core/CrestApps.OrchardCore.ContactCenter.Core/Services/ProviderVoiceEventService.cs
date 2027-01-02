using System.Diagnostics;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Telemetry;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Core.Models;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Provides the default implementation of <see cref="IProviderVoiceEventService"/>.
/// </summary>
public sealed partial class ProviderVoiceEventService : IProviderVoiceEventService
{
    private const int MaxIngestionAttempts = 3;

    private readonly IInteractionManager _interactionManager;
    private readonly ICallSessionManager _callSessionManager;
    private readonly IAgentProfileManager _agentManager;
    private readonly IContactCenterVoiceProviderResolver _voiceProviderResolver;
    private readonly ITelephonyProviderResolver _telephonyProviderResolver;
    private readonly IInteractionEventStore _eventStore;
    private readonly IContactCenterEventPublisher _publisher;
    private readonly IAgentPresenceManager _presenceManager;
    private readonly IProviderIdentityResolver _providerIdentityResolver;
    private readonly IProviderCommandStateService _providerCommandStateService;
    private readonly IContactCenterScopeExecutor _scopeExecutor;
    private readonly ISession _session;
    private readonly IVoiceIngressGate _ingressGate;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IDialerAbandonmentTracker _abandonmentTracker;
    private readonly Lazy<IAgentPreDialCoordinator> _preDialCoordinator;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProviderVoiceEventService"/> class.
    /// </summary>
    /// <param name="interactionManager">The interaction manager.</param>
    /// <param name="callSessionManager">The call session manager.</param>
    /// <param name="agentManager">The agent profile manager used to resolve the agent's user id when bridging an answered outbound call.</param>
    /// <param name="voiceProviderResolver">The voice provider resolver used to bridge answered outbound calls.</param>
    /// <param name="telephonyProviderResolver">The telephony provider resolver used to protect provider-scoped call identities.</param>
    /// <param name="eventStore">The interaction event store used to de-duplicate provider events.</param>
    /// <param name="publisher">The Contact Center event publisher.</param>
    /// <param name="presenceManager">The presence manager used to move agents into wrap-up after handled calls end.</param>
    /// <param name="providerIdentityResolver">The resolver used to canonicalize provider aliases before keying.</param>
    /// <param name="providerCommandStateService">The service used to persist outbound bridge intent.</param>
    /// <param name="scopeExecutor">The executor used to wake provider-command processing after commit.</param>
    /// <param name="session">The YesSql session used to commit provider truth before releasing the ingestion lock.</param>
    /// <param name="ingressGate">The provider-neutral gate that serializes each provider call stream.</param>
    /// <param name="clock">The clock used to stamp times.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="abandonmentTracker">The tracker that records when a person answers a dialer call and whether an agent reached them in time.</param>
    /// <param name="preDialCoordinator">The coordinator holding the agent leg parked while a dialed customer rings, when there is one.</param>
    public ProviderVoiceEventService(
        IInteractionManager interactionManager,
        ICallSessionManager callSessionManager,
        IAgentProfileManager agentManager,
        IContactCenterVoiceProviderResolver voiceProviderResolver,
        ITelephonyProviderResolver telephonyProviderResolver,
        IInteractionEventStore eventStore,
        IContactCenterEventPublisher publisher,
        IAgentPresenceManager presenceManager,
        IProviderIdentityResolver providerIdentityResolver,
        IProviderCommandStateService providerCommandStateService,
        IContactCenterScopeExecutor scopeExecutor,
        ISession session,
        IVoiceIngressGate ingressGate,
        IClock clock,
        ILogger<ProviderVoiceEventService> logger,
        IDialerAbandonmentTracker abandonmentTracker,
        Lazy<IAgentPreDialCoordinator> preDialCoordinator = null)
    {
        _interactionManager = interactionManager;
        _callSessionManager = callSessionManager;
        _agentManager = agentManager;
        _voiceProviderResolver = voiceProviderResolver;
        _telephonyProviderResolver = telephonyProviderResolver;
        _eventStore = eventStore;
        _publisher = publisher;
        _presenceManager = presenceManager;
        _providerIdentityResolver = providerIdentityResolver;
        _providerCommandStateService = providerCommandStateService;
        _scopeExecutor = scopeExecutor;
        _session = session;
        _ingressGate = ingressGate;
        _clock = clock;
        _logger = logger;
        _abandonmentTracker = abandonmentTracker;
        _preDialCoordinator = preDialCoordinator;
    }

    /// <inheritdoc/>
    public async Task<CallSession> IngestAsync(ProviderVoiceEvent providerEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(providerEvent);

        if (string.IsNullOrEmpty(providerEvent.ProviderCallId))
        {
            return null;
        }

        using var activity = ContactCenterDiagnostics.StartCallIngest(providerEvent.ProviderName, providerEvent.State);

        try
        {
            return await IngestCoreAsync(providerEvent, activity, cancellationToken);
        }
        catch (ConcurrencyException)
        {
            // The retry starts from the event as it was handed in, because the adjustments the attempt made
            // are derived from it and re-deriving them is what makes the retry equivalent to the first try.
            return await RetryInFreshScopeAsync(providerEvent, activity, cancellationToken);
        }
        catch (Exception ex)
        {
            CrestAppsOrchardCoreTelemetry.RecordException(activity, ex);

            throw;
        }
    }

    private async Task<CallSession> IngestCoreAsync(
        ProviderVoiceEvent providerEvent,
        Activity activity,
        CancellationToken cancellationToken)
    {
        // Canonicalize the provider identity before any interaction, call, or event key is built so that
        // provider-contributed aliases (for example "Default Asterisk") collapse to a single stable
        // identity ("Asterisk") instead of mutating the stored provider name.
        var canonicalProviderName = _providerIdentityResolver.Canonicalize(providerEvent.ProviderName);

        // Scope the provider-supplied idempotency key by the canonical provider so identical raw delivery
        // identifiers emitted by different providers (for example the same numeric id from Asterisk and
        // Telnyx) cannot collide in the shared interaction-event idempotency space. Non-provider domain
        // events are unaffected because this path only runs for normalized provider voice events.
        var legacyIdempotencyKey = providerEvent.IdempotencyKey;

        providerEvent = providerEvent with
        {
            ProviderName = canonicalProviderName,
            IdempotencyKey = ContactCenterClaimKeys.BuildProviderEventIdempotencyKey(
                canonicalProviderName,
                legacyIdempotencyKey),
        };

        // The gate is the single lock authority for the stream. When ingestion was reached through the
        // provider-neutral fan-out the lease is already held, and the gate satisfies this request
        // re-entrantly instead of taking a second lock on the same call.
        await using var acquiredLock = await _ingressGate.AcquireAsync(
            providerEvent.ProviderName,
            providerEvent.ProviderCallId,
            cancellationToken);

        Interaction interaction = null;
        var matchedByCallIdOnly = false;

        if (!string.IsNullOrWhiteSpace(providerEvent.ProviderName))
        {
            interaction = await _interactionManager.FindByProviderInteractionIdAsync(
                providerEvent.ProviderName,
                providerEvent.ProviderCallId,
                cancellationToken);
        }

        if (interaction is null)
        {
            interaction = await _interactionManager.FindByProviderInteractionIdAsync(providerEvent.ProviderCallId, cancellationToken);
            matchedByCallIdOnly = interaction is not null;
        }

        if (interaction is null)
        {
            // An unmatched event is usually noise, but it is also how a leg the platform itself originated -- the
            // agent leg of an answered outbound call -- reports that it failed: the leg is not registered against
            // the interaction, so its lifecycle lands here and is dropped. Record the state and hangup cause so a
            // leg that clears without ringing can be diagnosed from the log instead of only from its silence.
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "Received a provider voice event for call '{ProviderCallId}' that does not match any interaction. State={State}, HangupCause={HangupCause}, From={FromAddress}, To={ToAddress}.",
                    providerEvent.ProviderCallId.SanitizeLogValue(),
                    providerEvent.State,
                    providerEvent.HangupCause,
                    providerEvent.FromAddress.SanitizeLogValue(),
                    providerEvent.ToAddress.SanitizeLogValue());
            }

            RecordIngest(activity, providerEvent, ContactCenterDiagnostics.ProviderEventUnmatched);

            return null;
        }

        if (matchedByCallIdOnly &&
            !string.IsNullOrWhiteSpace(providerEvent.ProviderName) &&
            !string.IsNullOrWhiteSpace(interaction.ProviderName) &&
            !string.Equals(interaction.ProviderName, providerEvent.ProviderName, StringComparison.Ordinal) &&
            (_voiceProviderResolver.Get(interaction.ProviderName) is not null ||
                await _telephonyProviderResolver.GetAsync(interaction.ProviderName) is not null))
        {
            _logger.LogWarning(
                "Ignored provider voice event for call '{ProviderCallId}' from provider '{ProviderName}' because the call id matched an interaction owned by active provider '{StoredProviderName}'.",
                providerEvent.ProviderCallId.SanitizeLogValue(),
                providerEvent.ProviderName,
                interaction.ProviderName);
            RecordIngest(activity, providerEvent, ContactCenterDiagnostics.ProviderEventForeign);

            return null;
        }

        var providerNameCanonicalized = false;

        if (!string.IsNullOrWhiteSpace(providerEvent.ProviderName) &&
            !string.Equals(interaction.ProviderName, providerEvent.ProviderName, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Provider voice event for call '{ProviderCallId}' used provider '{ProviderName}', but the matching interaction was stored as '{StoredProviderName}'. Canonicalizing the interaction to the event provider.",
                providerEvent.ProviderCallId.SanitizeLogValue(),
                providerEvent.ProviderName,
                interaction.ProviderName);

            interaction.ProviderName = providerEvent.ProviderName;
            providerNameCanonicalized = true;
        }

        var duplicateEvent = !string.IsNullOrEmpty(providerEvent.IdempotencyKey) &&
            await _eventStore.ExistsByIdempotencyKeyAsync(providerEvent.IdempotencyKey, cancellationToken);

        if (!duplicateEvent &&
            !string.IsNullOrEmpty(legacyIdempotencyKey) &&
            !string.Equals(legacyIdempotencyKey, providerEvent.IdempotencyKey, StringComparison.Ordinal))
        {
            var interactionEvents = await _eventStore.GetByInteractionAsync(interaction.ItemId, cancellationToken);
            duplicateEvent = interactionEvents?.Any(interactionEvent =>
                string.Equals(interactionEvent.IdempotencyKey, legacyIdempotencyKey, StringComparison.Ordinal)) == true;
        }

        if (duplicateEvent)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(
                    "Skipping duplicate provider voice event with idempotency key '{IdempotencyKey}'.",
                    providerEvent.IdempotencyKey.SanitizeLogValue());
            }

            if (providerNameCanonicalized)
            {
                await _session.SaveChangesAsync(cancellationToken);
            }

            RecordIngest(activity, providerEvent, ContactCenterDiagnostics.ProviderEventDuplicate);

            return (!string.IsNullOrWhiteSpace(providerEvent.ProviderName)
                ? await _callSessionManager.FindByProviderCallIdAsync(
                    providerEvent.ProviderName,
                    providerEvent.ProviderCallId,
                    cancellationToken)
                : await _callSessionManager.FindByProviderCallIdAsync(providerEvent.ProviderCallId, cancellationToken))
                ?? await _callSessionManager.FindByInteractionIdAsync(interaction.ItemId, cancellationToken);
        }

        var now = providerEvent.OccurredUtc ?? _clock.UtcNow;
        var session = await EnsureSessionAsync(interaction, providerEvent, now, cancellationToken);

        if (session is null)
        {
            _logger.LogWarning(
                "Refused provider voice event for call '{ProviderCallId}' because the interaction-matched session is already bound to a different call.",
                providerEvent.ProviderCallId.SanitizeLogValue());

            await _session.SaveChangesAsync(cancellationToken);
            RecordIngest(activity, providerEvent, ContactCenterDiagnostics.ProviderEventConflict);

            return null;
        }

        if (GetDiscardReason(session, providerEvent, now) is { } discardReason)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(
                    "Ignored stale provider voice event '{IdempotencyKey}' for call '{ProviderCallId}'. Current state: {CurrentState}; incoming state: {IncomingState}; last provider event: {LastProviderEventUtc}; incoming event: {OccurredUtc}.",
                    providerEvent.IdempotencyKey.SanitizeLogValue(),
                    providerEvent.ProviderCallId.SanitizeLogValue(),
                    session.State,
                    providerEvent.State,
                    session.LastProviderEventUtc,
                    now);
            }

            await RecordLateAnswerAsync(session, interaction, providerEvent, now, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
            RecordDiscard(activity, providerEvent, discardReason);

            return session;
        }

        var previous = CallSessionSnapshot.Of(session);
        var previousState = previous.State;
        var interactionWasSettled = interaction.IsSettled;
        var wasClassified = session.Metadata.ContainsKey(ContactCenterConstants.TelephonyMetadata.AnswerClassification);

        ApplyState(session, interaction, ReportedState(session, providerEvent), now);
        ApplyProviderDetails(session, interaction, providerEvent, now);
        ApplyHangupCause(session, providerEvent);

        // The watermark is monotonic. Accepting a late terminal delivery must not rewind it, because a rewound
        // watermark would re-admit deliveries the machine has already decided are stale.
        session.LastProviderEventUtc = session.LastProviderEventUtc.HasValue && session.LastProviderEventUtc.Value > now
            ? session.LastProviderEventUtc.Value
            : now;

        if (providerEvent.SequenceNumber.HasValue)
        {
            session.HighWaterSequence = session.HighWaterSequence.HasValue
                ? Math.Max(session.HighWaterSequence.Value, providerEvent.SequenceNumber.Value)
                : providerEvent.SequenceNumber.Value;
        }

        // A handled call ending is what releases the agent from the interaction. Whether that release parks the
        // agent in wrap-up or returns them straight to a ready state depends on how the call was routed.
        // A campaign call nobody connected an agent to -- it rang out, a machine answered, the customer hung up while
        // the agent was being joined -- was never the agent's call, so it neither parks them in wrap-up nor asks them
        // for a disposition: the dialer dispositions it on its own and routing releases the agent.
        var endedWithoutAgent = IsTerminalState(providerEvent.State) && RecordDialerAttemptEnd(session, interaction, now);

        // A person who answered and gave up waiting for an agent was abandoned once they had waited past the threshold.
        if (endedWithoutAgent)
        {
            await _abandonmentTracker.RecordEndedWithoutAgentAsync(interaction, now, cancellationToken);
        }

        // An agent leg parked while the customer rang has nobody to wait for once the call is over: it rang out, was busy,
        // a machine answered, or the customer hung up first.
        if (IsTerminalState(providerEvent.State))
        {
            ScheduleParkedAgentLegRelease(interaction);
        }

        var handledCallEnded = IsTerminalState(providerEvent.State) &&
            !endedWithoutAgent &&
            !string.IsNullOrEmpty(session.AgentId) &&
            (session.AnsweredUtc.HasValue || interaction.AnsweredUtc.HasValue);

        // Wrap-up (after-call work) is only for ACD-routed queue and campaign work, where the platform manages
        // the agent's status so they can document and disposition the interaction before the next assignment. A
        // direct-to-agent (personal line) call is treated like a manual call: there is nothing to disposition, so
        // the agent goes back to their ready state rather than into wrap-up. So does a call a machine answered: the
        // agent was never connected to it, and it goes back to the queue on its own.
        var startsWrapUp = handledCallEnded &&
            session.HangupCause != HangupCause.AnsweringMachine &&
            ContactCenterConstants.QueueStartsAfterCallWork(interaction.QueueId);

        if (startsWrapUp)
        {
            interaction.WrapUpStartedUtc ??= now;
        }

        await _callSessionManager.UpdateAsync(session, cancellationToken: cancellationToken);
        await _interactionManager.UpdateAsync(interaction, cancellationToken: cancellationToken);

        foreach (var eventType in await CallSessionEventTypes.ResolveAsync(previous, session, interactionWasSettled, interaction.ItemId, _eventStore, cancellationToken))
        {
            var idempotencyKey = ResolveEventIdempotencyKey(providerEvent.IdempotencyKey, eventType);

            await PublishStateEventAsync(eventType, session, interaction, providerEvent, previousState, now, idempotencyKey, cancellationToken);
        }

        // A campaign call the agent was connected to, but whose connect was only learned from its end, still made the
        // agent's time on it a call: they are put on it as of when they joined, before the end moves them on.
        if (handledCallEnded)
        {
            await _presenceManager.ConnectHeldAgentAsync(
                session.AgentId,
                interaction,
                DialerCallMetadata.GetAgentJoinedUtc(interaction) ?? session.AnsweredUtc ?? interaction.AnsweredUtc ?? now,
                cancellationToken);
        }

        // After the call's own events, which caused it, and at their instant: a release is never on record before
        // the hangup that made it.
        if (startsWrapUp)
        {
            await _presenceManager.StartWrapUpAsync(session.AgentId, new AgentStateChangeContext { InteractionId = interaction.ItemId, ChangedUtc = now }, cancellationToken);
        }
        else if (handledCallEnded)
        {
            // A direct or manual call leaves no after-call work: the agent is ready again (a no-op unless on a call).
            await _presenceManager.CompleteWorkAsync(session.AgentId, new AgentStateChangeContext { InteractionId = interaction.ItemId, ChangedUtc = now }, cancellationToken);
        }

        if (providerEvent.State == VoiceCallState.Connected)
        {
            await StageAnsweredOutboundBridgeAsync(session, interaction, now, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);
        RecordIngestApplied(activity, providerEvent, session, interaction, previousState, wasClassified);

        return session;
    }

    private async Task<CallSession> EnsureSessionAsync(
        Interaction interaction,
        ProviderVoiceEvent providerEvent,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var session = (!string.IsNullOrWhiteSpace(providerEvent.ProviderName)
            ? await _callSessionManager.FindByProviderCallIdAsync(
                providerEvent.ProviderName,
                providerEvent.ProviderCallId,
                cancellationToken)
            : await _callSessionManager.FindByProviderCallIdAsync(providerEvent.ProviderCallId, cancellationToken))
            ?? await _callSessionManager.FindByInteractionIdAsync(interaction.ItemId, cancellationToken);

        if (session is not null)
        {
            if (string.IsNullOrWhiteSpace(session.ProviderCallId) &&
                !string.IsNullOrWhiteSpace(providerEvent.ProviderCallId))
            {
                session.ProviderCallId = providerEvent.ProviderCallId;

                if (string.IsNullOrWhiteSpace(session.ProviderName))
                {
                    session.ProviderName = providerEvent.ProviderName;
                }

                await _callSessionManager.UpdateAsync(session, cancellationToken: cancellationToken);
            }
            else if (!string.IsNullOrWhiteSpace(session.ProviderCallId) &&
                     !string.IsNullOrWhiteSpace(providerEvent.ProviderCallId) &&
                     !string.Equals(session.ProviderCallId, providerEvent.ProviderCallId, StringComparison.Ordinal))
            {
                // The interaction-matched session is bound to a DIFFERENT call id.
                // Returning null causes IngestCoreAsync to refuse this event rather
                // than mis-applying it to the wrong session.
                return null;
            }

            return session;
        }

        session = await _callSessionManager.NewAsync(cancellationToken: cancellationToken);
        session.InteractionId = interaction.ItemId;
        session.ActivityItemId = interaction.ActivityItemId;
        session.ProviderName = interaction.ProviderName ?? providerEvent.ProviderName;
        session.ProviderCallId = providerEvent.ProviderCallId;
        session.Direction = interaction.Direction;
        session.AgentId = interaction.AgentId;
        session.QueueId = interaction.QueueId;
        session.FromAddress = providerEvent.FromAddress ?? interaction.CustomerAddress;
        session.ToAddress = providerEvent.ToAddress;

        // Seed the freshly created session with the interaction's pre-event state instead of the incoming
        // provider state. When the very first observed provider state is terminal (for example, a
        // reconciliation sweep that discovers the call no longer exists on the provider), this preserves a
        // real non-terminal -> terminal transition so the CallEnded event is still published and queue,
        // reservation, and agent cleanup runs. Without this seed the session would be created already
        // terminal, ResolveEventTypes would see no transition, and the offer would never be released.
        session.MirrorProviderState(ResolveInitialSessionState(interaction));
        session.RecordingState = interaction.RecordingState;
        session.RecordingReference = interaction.RecordingReference;
        session.CreatedUtc = now;
        session.LastProviderEventUtc = now;
        await _callSessionManager.CreateAsync(session, cancellationToken: cancellationToken);

        await PublishSessionCreatedAsync(session, interaction, now, cancellationToken);

        return session;
    }

    private static string GetDiscardReason(CallSession session, ProviderVoiceEvent providerEvent, DateTime occurredUtc)
    {
        return VoiceStreamOrdering.GetDiscardReason(
            new VoiceStreamWatermark
            {
                Phase = GetLifecyclePhase(session.State),
                HighWaterSequence = session.HighWaterSequence,
                LastEventUtc = session.LastProviderEventUtc,
            },
            new VoiceStreamDelivery
            {
                Phase = GetLifecyclePhase(providerEvent.State),
                SequenceNumber = providerEvent.SequenceNumber,
                OccurredUtc = occurredUtc,
            });
    }

    private static VoiceCallLifecyclePhase GetLifecyclePhase(VoiceCallState state)
    {
        return state switch
        {
            VoiceCallState.Planned => VoiceCallLifecyclePhase.Planned,
            VoiceCallState.Dialing => VoiceCallLifecyclePhase.Alerting,
            VoiceCallState.Ringing => VoiceCallLifecyclePhase.Alerting,
            VoiceCallState.Connected => VoiceCallLifecyclePhase.Established,
            VoiceCallState.OnHold => VoiceCallLifecyclePhase.Established,
            VoiceCallState.Ending => VoiceCallLifecyclePhase.Ending,
            _ => VoiceCallLifecyclePhase.Terminal,
        };
    }

    private static void ApplyState(CallSession session, Interaction interaction, VoiceCallState state, DateTime now)
    {
        session.MirrorProviderState(state);
        session.IsMuted = state is VoiceCallState.Ended or
            VoiceCallState.Failed or
            VoiceCallState.NoAnswer or
            VoiceCallState.Rejected or
            VoiceCallState.Canceled or
            VoiceCallState.Transferred
            ? false
            : session.IsMuted;

        switch (state)
        {
            case VoiceCallState.Dialing:
            case VoiceCallState.Ringing:
                session.StartedUtc ??= now;
                break;
            case VoiceCallState.Connected:
                session.StartedUtc ??= now;
                session.AnsweredUtc ??= now;
                EndHold(session, now);
                break;
            case VoiceCallState.OnHold:
                StartHold(session, now);
                break;
            case VoiceCallState.Ending:
                break;
            case VoiceCallState.Ended:
            case VoiceCallState.Failed:
            case VoiceCallState.NoAnswer:
            case VoiceCallState.Rejected:
            case VoiceCallState.Canceled:
            case VoiceCallState.Transferred:
                session.EndedUtc ??= now;
                EndHold(session, now);

                if (session.AnsweredUtc.HasValue)
                {
                    session.TalkSeconds = Math.Max(0, (now - session.AnsweredUtc.Value).TotalSeconds - session.HoldSeconds);
                }

                break;
        }

        // The call session is the authority for a provider-backed call, and this projection keeps the interaction
        // reporting the same thing the session does. Ordering was already decided upstream, so re-deciding it
        // here with the interaction lifecycle table would let the two records disagree instead of agreeing.
        interaction.MirrorSessionStatus(VoiceCallInteractionStatus.From(state));

        switch (state)
        {
            case VoiceCallState.Connected:
                interaction.StartedUtc ??= now;
                interaction.AnsweredUtc ??= now;
                break;
            case VoiceCallState.Ended:
            case VoiceCallState.Failed:
            case VoiceCallState.NoAnswer:
            case VoiceCallState.Rejected:
            case VoiceCallState.Canceled:
            case VoiceCallState.Transferred:
                interaction.EndedUtc ??= now;
                break;
        }
    }

    private static void ApplyProviderDetails(CallSession session, Interaction interaction, ProviderVoiceEvent providerEvent, DateTime now)
    {
        if (!string.IsNullOrWhiteSpace(providerEvent.ProviderName))
        {
            session.ProviderName = providerEvent.ProviderName;
            interaction.ProviderName = providerEvent.ProviderName;
        }

        if (!string.IsNullOrWhiteSpace(providerEvent.FromAddress))
        {
            session.FromAddress = providerEvent.FromAddress;
        }

        if (!string.IsNullOrWhiteSpace(providerEvent.ToAddress))
        {
            session.ToAddress = providerEvent.ToAddress;
        }

        // A terminal call is normalized as not muted by ApplyState, which runs first. Re-applying a provider
        // mute flag here would contradict that decision and leave an ended call flagged as muted, so the flag
        // is honored only while the call is still live.
        if (providerEvent.IsMuted.HasValue && !IsTerminalState(session.State))
        {
            session.IsMuted = providerEvent.IsMuted.Value;
        }

        if (providerEvent.RecordingState.HasValue)
        {
            var previousRecordingState = interaction.RecordingState;

            session.RecordingState = providerEvent.RecordingState.Value;
            interaction.RecordingState = providerEvent.RecordingState.Value;

            // Maintain the same secure-pause invariants the recording service enforces, so a provider-reported
            // pause is visible to the auto-resume guard (which selects on a non-null timestamp) and a provider
            // resume or stop never leaves a stale pause timestamp or justification behind. Stamp the pause time
            // only on the transition into paused: a provider that re-emits Paused on ordinary call updates must
            // not keep pushing the auto-resume deadline forward and let a pause outlive its configured window.
            if (providerEvent.RecordingState.Value == RecordingState.Paused)
            {
                if (previousRecordingState != RecordingState.Paused || interaction.RecordingPausedUtc is null)
                {
                    interaction.RecordingPausedUtc = now;
                }
            }
            else
            {
                interaction.RecordingPausedUtc = null;
                interaction.RecordingPauseReason = null;
            }
        }

        if (!string.IsNullOrWhiteSpace(providerEvent.RecordingReference))
        {
            session.RecordingReference = providerEvent.RecordingReference;
            interaction.RecordingReference = providerEvent.RecordingReference;
        }

        ApplyTopology(session, providerEvent, now);

        if (providerEvent.Metadata.Count > 0)
        {
            foreach (var entry in providerEvent.Metadata)
            {
                session.Metadata[entry.Key] = entry.Value;
            }
        }

        if (providerEvent.AnswerClassification.HasValue)
        {
            var classificationValue = providerEvent.AnswerClassification.Value.ToString();

            session.Metadata[ContactCenterConstants.TelephonyMetadata.AnswerClassification] = classificationValue;
            interaction.TechnicalMetadata[ContactCenterConstants.TelephonyMetadata.AnswerClassification] = classificationValue;
        }
    }

    private static void ApplyTopology(CallSession session, ProviderVoiceEvent providerEvent, DateTime now)
    {
        CallTopologyProjector.ApplyReportedParticipation(
            session,
            providerEvent.IsConference,
            providerEvent.ParticipantCount,
            now);

        // A per-call event names no leg; the projector decides which observed leg it describes.
        var providerLegId = CallTopologyProjector.ResolveEventLegId(session, providerEvent.ProviderCallId, providerEvent.ProviderLegId);

        if (string.IsNullOrEmpty(providerLegId))
        {
            return;
        }

        // The event that belongs to the session's own call describes the party the contact center is serving.
        // The comparison is made on the call, not on the leg: a provider that publishes per-leg events names the
        // leg in a different identifier space than the call (Telnyx reports call_leg_id for the leg and
        // call_control_id for the call), so comparing the leg against the call identifier compares two spaces
        // that can never match and left the customer -- the one party whose role is always known -- recorded as
        // Unknown. An event carried on any other call belongs to a party the platform did not originate, so its
        // role is left undetermined rather than guessed.
        var role = string.Equals(providerEvent.ProviderCallId, session.ProviderCallId, StringComparison.Ordinal)
            ? CallPartyRole.Customer
            : CallPartyRole.Unknown;

        var address = session.Direction == InteractionDirection.Inbound
            ? session.FromAddress
            : session.ToAddress;

        if (IsTerminalState(providerEvent.State))
        {
            // The session's own hangup cause is assigned after this projection runs, so the event's cause is
            // read directly rather than a field that is still null on the delivery that ends the call.
            CallTopologyProjector.EndLeg(session, providerLegId, now, providerEvent.HangupCause);

            // Every remaining leg ends with the call. A terminal session accepts no further deliveries, so a
            // leg left open here would stay open, and the bridge would keep claiming a party that has gone.
            CallTopologyProjector.EndRemainingLegs(session, now);

            // Stopping an engagement is refused once the call is terminal, so an engagement left live here
            // could never be closed by the supervisor who opened it and would report someone as listening to a
            // call that has ended.
            CallTopologyProjector.EndRemainingMonitorSessions(session, now);
            CallTopologyProjector.DestroyBridge(session, now);

            return;
        }

        var status = MapCallLegStatus(providerEvent.State);

        CallTopologyProjector.UpsertLeg(session, providerLegId, role, status, now, address);

        if (status is CallLegStatus.Answered or CallLegStatus.OnHold)
        {
            CallTopologyProjector.EnsureBridge(session, session.Bridge?.ProviderBridgeId, now);
            CallTopologyProjector.Join(session, providerLegId, role, now, address: address);
        }
    }

    private static CallLegStatus MapCallLegStatus(VoiceCallState state)
    {
        return state switch
        {
            VoiceCallState.Planned => CallLegStatus.Unknown,
            VoiceCallState.Dialing => CallLegStatus.Dialing,
            VoiceCallState.Ringing => CallLegStatus.Ringing,
            VoiceCallState.Connected => CallLegStatus.Answered,
            VoiceCallState.OnHold => CallLegStatus.OnHold,
            VoiceCallState.Ending => CallLegStatus.Answered,
            _ => CallLegStatus.Unknown,
        };
    }

    private static VoiceCallState ResolveInitialSessionState(Interaction interaction)
    {
        return interaction.Status switch
        {
            InteractionStatus.Connected => VoiceCallState.Connected,
            InteractionStatus.Held => VoiceCallState.OnHold,
            InteractionStatus.Transferring => VoiceCallState.Connected,
            InteractionStatus.Conferenced => VoiceCallState.Connected,
            _ => VoiceCallState.Ringing,
        };
    }

    // A provider that reports a terminal state without a release cause has still reported the outcome
    // through the state itself, so the cause is derived from it rather than left unset. No call may end
    // without a recorded cause, because an unrecorded one cannot be counted in compliance or abandon
    // reporting later.
    private static HangupCause InferHangupCause(VoiceCallState state)
    {
        return state switch
        {
            VoiceCallState.Ended => HangupCause.NormalClearing,
            VoiceCallState.Transferred => HangupCause.NormalClearing,
            VoiceCallState.NoAnswer => HangupCause.NoAnswer,
            VoiceCallState.Rejected => HangupCause.Rejected,
            VoiceCallState.Canceled => HangupCause.Canceled,
            _ => HangupCause.Failed,
        };
    }

    private static bool IsTerminalState(VoiceCallState state)
        => VoiceCallStateProjection.IsTerminal(state);


    private static string ResolveEventIdempotencyKey(string providerEventKey, string eventType)
    {
        if (string.IsNullOrEmpty(providerEventKey) ||
            eventType == ContactCenterConstants.Events.CallSessionUpdated)
        {
            return providerEventKey;
        }

        return ContactCenterClaimKeys.BuildProviderDomainEventIdempotencyKey(providerEventKey, eventType);
    }
}
