using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Provides the default implementation of <see cref="IOrphanedActivityRecoveryService"/>.
/// </summary>
public sealed class OrphanedActivityRecoveryService : IOrphanedActivityRecoveryService
{
    // The activity statuses the campaign report aggregates as "in progress". These are the states a record can be
    // stranded in when the reservation/interaction that owned it is released without the activity being rolled
    // forward to a terminal state or back to Pending.
    private static readonly ActivityStatus[] _intermediateStatuses =
    [
        ActivityStatus.Reserved,
        ActivityStatus.Dialing,
        ActivityStatus.AwaitingAgentResponse,
        ActivityStatus.AwaitingCustomerAnswer,
        ActivityStatus.InProgress,
    ];

    private const string OrphanRecoveredReasonCode = "orphaned-recovered";

    /// <summary>
    /// The reason recorded on an inbound call whose caller hung up before any agent answered.
    /// </summary>
    internal const string CallerAbandonedReasonCode = "caller-abandoned";

    private readonly ISession _session;
    private readonly IInteractionManager _interactionManager;
    private readonly IActivityReservationManager _reservationManager;
    private readonly IContactCenterActivityWriter _activityWriter;
    private readonly IContactCenterWorkStateService _workStateService;
    private readonly IActivityQueueService _queueService;
    private readonly IQueueItemManager _queueItemManager;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IDialerAttemptFinalizer _dialerAttemptFinalizer;
    private readonly IInteractionEventStore _eventStore;
    private readonly TimeSpan _longestWrapUp;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrphanedActivityRecoveryService"/> class.
    /// </summary>
    /// <param name="session">The YesSql session used to find stale intermediate-status activities.</param>
    /// <param name="interactionManager">The interaction manager used to confirm no live call is attached.</param>
    /// <param name="reservationManager">The reservation manager used to confirm no live reservation is attached.</param>
    /// <param name="activityWriter">The writer used to roll the activity forward or back with concurrency retry.</param>
    /// <param name="workStateService">The work-state service used to clear the routing projection.</param>
    /// <param name="queueService">The queue service used to re-enqueue a recovered activity.</param>
    /// <param name="queueItemManager">The queue item manager used to drop any lingering queue item.</param>
    /// <param name="clock">The clock used to evaluate staleness and stamp completion.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="dialerAttemptFinalizer">
    /// The finalizer that dispositions a campaign attempt that ended before an agent was connected, when the call's own
    /// end did not (the event was lost or failed), instead of dialing it again or failing it.
    /// </param>
    /// <param name="eventStore">The interaction event log, which says whether an inbound caller abandoned the call.</param>
    /// <param name="availabilityOptions">How long an agent may wrap up a call.</param>
    public OrphanedActivityRecoveryService(
        ISession session,
        IInteractionManager interactionManager,
        IActivityReservationManager reservationManager,
        IContactCenterActivityWriter activityWriter,
        IContactCenterWorkStateService workStateService,
        IActivityQueueService queueService,
        IQueueItemManager queueItemManager,
        IClock clock,
        ILogger<OrphanedActivityRecoveryService> logger,
        IDialerAttemptFinalizer dialerAttemptFinalizer,
        IInteractionEventStore eventStore,
        IOptions<AgentAvailabilityOptions> availabilityOptions)
    {
        _session = session;
        _interactionManager = interactionManager;
        _reservationManager = reservationManager;
        _activityWriter = activityWriter;
        _workStateService = workStateService;
        _queueService = queueService;
        _queueItemManager = queueItemManager;
        _clock = clock;
        _logger = logger;
        _dialerAttemptFinalizer = dialerAttemptFinalizer;
        _eventStore = eventStore;

        // A minute longer than the agent availability recovery waits, so that it always goes first.
        _longestWrapUp = availabilityOptions.Value.MaximumWrapUpDuration + TimeSpan.FromMinutes(1);
    }

    /// <inheritdoc/>
    public async Task<int> RecoverAsync(TimeSpan gracePeriod, int maxToRecover, CancellationToken cancellationToken = default)
    {
        if (maxToRecover <= 0)
        {
            return 0;
        }

        var now = _clock.UtcNow;
        var cutoff = now - gracePeriod;

        // Bound the scan to records that have not been reserved recently. The interaction and reservation checks
        // below are what actually make a live call safe from recovery; this predicate only keeps the candidate
        // set small on a busy campaign, where most intermediate-status records are fresh active offers.
        //
        // Exclude AI-automatic activities entirely. Those are owned end to end by the omnichannel AI voice
        // processor, not by the Contact Center agent machinery: they carry no CC reservation or interaction, so
        // this recovery would always read them as orphans and either requeue them onto an agent campaign queue or
        // mark a live AI call Failed — racing the call's own conclusion. InteractionType is the authoritative
        // AI-vs-agent axis (every agent-dialed mode, including Power/Progressive/Preview, is Manual) and is indexed.
        var candidates = await ReadCandidatesAsync(cutoff, maxToRecover, cancellationToken);

        return await RecoverCandidatesAsync(candidates, now, cancellationToken);
    }

    /// <summary>
    /// Runs the recovery decision for each candidate, isolating a failure to the one record it happened on so a
    /// single bad activity cannot abort the batch. Exposed to the test project so the decision matrix can be
    /// verified without a live YesSql session.
    /// </summary>
    internal async Task<int> RecoverCandidatesAsync(IEnumerable<OmnichannelActivity> candidates, DateTime now, CancellationToken cancellationToken)
    {
        var recovered = 0;

        foreach (var activity in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (await RecoverOneAsync(activity, now, cancellationToken))
                {
                    recovered++;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to recover orphaned Contact Center activity '{ActivityItemId}'.",
                    activity.ItemId.SanitizeLogValue());
            }
        }

        return recovered;
    }

    /// <inheritdoc/>
    public async Task<OrphanedActivitySearch> FindAsync(TimeSpan gracePeriod, int maxToFind, CancellationToken cancellationToken = default)
    {
        if (maxToFind <= 0)
        {
            return new OrphanedActivitySearch([], ReadAll: false);
        }

        var now = _clock.UtcNow;
        var cutoff = now - gracePeriod;

        // One more than is examined says whether any were left out.
        var candidates = await ReadCandidatesAsync(cutoff, maxToFind + 1, cancellationToken);
        var orphans = new List<OrphanedActivity>();

        foreach (var activity in candidates.Take(maxToFind))
        {
            var interaction = await FindOrphanInteractionAsync(activity, now, cancellationToken);

            if (!interaction.IsOrphan)
            {
                continue;
            }

            orphans.Add(new OrphanedActivity(
                activity.ItemId,
                activity.CampaignId,
                activity.Status.ToString(),
                activity.ReservedUtc,
                !WasConnected(activity, interaction.Interaction)));
        }

        return new OrphanedActivitySearch(orphans, ReadAll: candidates.Count <= maxToFind);
    }

    private async Task<IList<OmnichannelActivity>> ReadCandidatesAsync(DateTime cutoff, int max, CancellationToken cancellationToken)
        => [.. await _session
            .Query<OmnichannelActivity, OmnichannelActivityIndex>(
                index => index.Status.IsIn(_intermediateStatuses) &&
                    index.InteractionType != ActivityInteractionType.Automated &&
                    (index.ReservedUtc == null || index.ReservedUtc < cutoff),
                collection: OmnichannelConstants.CollectionName)
            .OrderBy(index => index.Id)
            .Take(max)
            .ListAsync(cancellationToken)];

    private async Task<bool> RecoverOneAsync(OmnichannelActivity activity, DateTime now, CancellationToken cancellationToken)
    {
        var (isOrphan, interaction) = await FindOrphanInteractionAsync(activity, now, cancellationToken);

        if (!isOrphan)
        {
            return false;
        }

        // A campaign call that ended before any agent was connected is the dialer's to disposition: its own end should
        // have done it, and when that was lost this finishes it the same way rather than dialing it again or failing it.
        if (await TryFinalizeDialerAttemptAsync(interaction, cancellationToken))
        {
            return true;
        }

        // An inbound caller who hung up before any agent answered -- in the phone menu or while waiting -- abandoned
        // the call. Nothing else closes the record of such a call, and failing it here reported every caller who gave
        // up as a call that broke: live, two callers who hung up in the menu were both recorded as failed.
        if (await IsAbandonedInboundCallAsync(interaction, cancellationToken))
        {
            await CloseAsync(activity, now, ActivityStatus.Cancelled, CallerAbandonedReasonCode, cancellationToken);

            return true;
        }

        // A record that reached InProgress, or whose interaction was answered, may already have reached the
        // customer. Never re-dial it; move it to a terminal state so it stops inflating the in-progress count. A
        // record still in a pre-answer status (Reserved/Dialing/Awaiting*) with no answered interaction was never
        // connected, so it is safe to return to Pending for a fresh offer.
        //
        // A call a machine answered (an answering machine or fax, screened out before any agent was connected) was
        // answered by nobody: it goes back in the queue to be tried again like a call that rang out.
        if (WasConnected(activity, interaction))
        {
            await TerminateAsync(activity, now, cancellationToken);
        }
        else
        {
            await RequeueAsync(activity, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Decides whether an activity is an orphan: stranded with nothing live behind it. The same checks recovery makes, so a
    /// read-only listing and the sweep never disagree about which activities are stuck.
    /// </summary>
    private async Task<(bool IsOrphan, Interaction Interaction)> FindOrphanInteractionAsync(OmnichannelActivity activity, DateTime now, CancellationToken cancellationToken)
    {
        // AI-automatic work is owned end to end by the omnichannel AI voice processor, not by the Contact Center
        // agent machinery. It carries no CC reservation or interaction, so the checks below would always read it as
        // an orphan and either requeue it onto an agent campaign queue or mark a live AI call Failed — racing the
        // call's own conclusion. The candidate query already excludes these; this guard makes the exclusion hold
        // even when a caller supplies candidates directly. InteractionType is the authoritative AI-vs-agent axis
        // (every agent-dialed mode, including Power/Progressive/Preview, is Manual).
        if (activity.InteractionType == ActivityInteractionType.Automated)
        {
            return (false, null);
        }

        // A live reservation means this is still a ringing offer the reservation-expiry sweep owns, not an orphan.
        if (!string.IsNullOrEmpty(activity.ReservationId))
        {
            var reservation = await _reservationManager.FindByIdAsync(activity.ReservationId, cancellationToken);

            if (reservation is not null && !reservation.IsResolved && reservation.ExpiresUtc > now)
            {
                return (false, null);
            }
        }

        // An unsettled interaction means a call is still live (or is a long-running connected call). Never touch
        // it - this is the guard that keeps a slow but genuine call safe regardless of how old its reservation is.
        var interaction = await _interactionManager.FindByActivityIdAsync(activity.ItemId, cancellationToken);

        if (interaction is not null && !interaction.IsSettled)
        {
            return (false, null);
        }

        // The call is over but its agent is still wrapping it up, and the disposition they give is what finishes the
        // record. Live, an agent taking longer than the grace period over a call an AI handed them had it failed under
        // them. A wrap-up nobody finishes is over once it runs past the longest allowed. The agent availability recovery
        // closes it for an agent who is still wrapping up, and nothing does for one who signed out, so the time decides.
        if (interaction is { WrapUpStartedUtc: { } started, WrapUpCompletedUtc: null } && started + _longestWrapUp > now)
        {
            return (false, null);
        }

        return (true, interaction);
    }

    private async Task<bool> TryFinalizeDialerAttemptAsync(Interaction interaction, CancellationToken cancellationToken)
    {
        if (_dialerAttemptFinalizer is null || !DialerCallMetadata.IsAwaitingAgent(interaction))
        {
            return false;
        }

        var outcome = DialerCallMetadata.GetOutcome(interaction);

        if (string.IsNullOrEmpty(outcome))
        {
            outcome = !interaction.AnsweredUtc.HasValue
                ? DialerAttemptOutcomes.NoAnswer
                : WasAnsweredByMachine(interaction)
                    ? DialerAttemptOutcomes.AnsweringMachine
                    : DialerAttemptOutcomes.Disconnected;
        }

        if (!DialerAttemptOutcomes.IsPreConnect(outcome))
        {
            return false;
        }

        var result = await _dialerAttemptFinalizer.FinalizeAsync(new DialerAttemptFinalizationRequest
        {
            ActivityItemId = interaction.ActivityItemId,
            InteractionId = interaction.ItemId,
            Outcome = outcome,
            Trigger = "OrphanRecovery",
        }, cancellationToken);

        if (result is DialerAttemptFinalizationResult.Dispositioned or DialerAttemptFinalizationResult.AlreadyFinished)
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "Recovered orphaned dialer activity '{ActivityItemId}' by dispositioning its unconnected attempt as {Outcome}; it was not re-dialed.",
                    interaction.ActivityItemId.SanitizeLogValue(),
                    outcome);
            }

            return true;
        }

        return false;
    }

    private async Task TerminateAsync(OmnichannelActivity activity, DateTime now, CancellationToken cancellationToken)
    {
        await CloseAsync(activity, now, ActivityStatus.Failed, OrphanRecoveredReasonCode, cancellationToken);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Recovered orphaned Contact Center activity '{ActivityItemId}' to Failed because it may have connected; it was not re-dialed.",
                activity.ItemId.SanitizeLogValue());
        }
    }

    private async Task CloseAsync(OmnichannelActivity activity, DateTime now, ActivityStatus status, string reasonCode, CancellationToken cancellationToken)
    {
        await DropQueueItemAsync(activity.ItemId, requeue: false, cancellationToken);

        var workState = await ClearWorkStateAsync(activity.ItemId, ActivityAssignmentStatus.Released, cancellationToken);

        await _activityWriter.UpdateAsync(activity.ItemId, target =>
        {
            target.Status = status;
            target.TerminalReasonCode = reasonCode;
            target.CompletedUtc = now;
            ContactCenterWorkStateProjector.Apply(target, workState);
        }, cancellationToken);

        if (status != ActivityStatus.Failed && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Closed orphaned Contact Center activity '{ActivityItemId}' as {Status} ({ReasonCode}).",
                activity.ItemId.SanitizeLogValue(),
                status,
                reasonCode);
        }
    }

    private async Task<bool> IsAbandonedInboundCallAsync(Interaction interaction, CancellationToken cancellationToken)
    {
        if (interaction is not { Direction: InteractionDirection.Inbound } || _eventStore is null)
        {
            return false;
        }

        // Only a recorded abandon: an inbound call with no events at all reads as abandoned to the classifier, and a
        // record is only closed here on evidence.
        var events = await _eventStore.GetByAggregateWindowAsync(
            nameof(Interaction),
            InteractionOutcomeClassifier.EvidenceEventTypes,
            [interaction.ItemId],
            interaction.CreatedUtc,
            (interaction.EndedUtc ?? interaction.CreatedUtc).AddDays(1),
            cancellationToken);

        return events.Any(value => value?.EventType == ContactCenterConstants.Events.CallAbandoned) &&
            InteractionOutcomeClassifier.FromEvents(events).IsAbandoned(interaction);
    }

    private static bool WasConnected(OmnichannelActivity activity, Interaction interaction)
        => activity.Status == ActivityStatus.InProgress ||
            interaction?.AnsweredUtc is not null && !WasAnsweredByMachine(interaction);

    private static bool WasAnsweredByMachine(Interaction interaction)
        => interaction.TechnicalMetadata.TryGetValue(ContactCenterConstants.TelephonyMetadata.AnswerClassification, out var classification) &&
            classification is nameof(AnswerClassification.Machine) or nameof(AnswerClassification.Fax);

    private async Task RequeueAsync(OmnichannelActivity activity, CancellationToken cancellationToken)
    {
        // The dialer profile the record was queued with goes back with it. Re-queued without one, the paced dialer
        // skipped the record's queue and the record was offered to agents as if it were an inbound call instead.
        var dialerProfileId = (await _queueItemManager.FindByActivityIdAsync(activity.ItemId, cancellationToken))?.DialerProfileId;
        var workState = await ClearWorkStateAsync(activity.ItemId, ActivityAssignmentStatus.Available, cancellationToken);

        await _activityWriter.UpdateAsync(activity.ItemId, target =>
        {
            target.Status = ActivityStatus.Pending;
            ContactCenterWorkStateProjector.Apply(target, workState);
        }, cancellationToken);

        // Drop any lingering queue item so a fresh Waiting item can be created, then re-enqueue onto the campaign
        // queue so an available agent is offered the record again.
        await DropQueueItemAsync(activity.ItemId, requeue: true, cancellationToken);

        if (!string.IsNullOrEmpty(activity.CampaignId))
        {
            var queueId = ContactCenterConstants.CampaignQueue.CreateId(activity.CampaignId);
            await _queueService.EnqueueAsync(activity.ItemId, queueId, priority: null, dialerProfileId, cancellationToken);
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Recovered orphaned Contact Center activity '{ActivityItemId}' to Pending and re-queued it; it was never answered.",
                activity.ItemId.SanitizeLogValue());
        }
    }

    private async Task DropQueueItemAsync(string activityItemId, bool requeue, CancellationToken cancellationToken)
    {
        var queueItem = await _queueItemManager.FindByActivityIdAsync(activityItemId, cancellationToken);

        if (queueItem is null)
        {
            return;
        }

        // For a re-queue we only need to clear a stale reserved/assigned item so EnqueueAsync will create a fresh
        // Waiting one (it returns any existing Waiting/Reserved/Assigned item untouched). For a terminate we drop
        // any still-active item so nothing offers the now-Failed activity. That includes the agentless Assigned item of a
        // call an over-dialing campaign placed: once its interaction has settled it is no longer in flight, and left in
        // place it would be counted as a call in flight for good.
        var isActive = queueItem.Status is QueueItemStatus.Waiting or QueueItemStatus.Reserved or QueueItemStatus.Assigned;

        if (requeue && queueItem.Status == QueueItemStatus.Waiting)
        {
            return;
        }

        if (!isActive)
        {
            return;
        }

        queueItem.ReservationId = null;
        queueItem.AgentId = null;

        await _queueService.DequeueAsync(queueItem, QueueItemStatus.Removed, cancellationToken);
    }

    private async Task<ContactCenterWorkState> ClearWorkStateAsync(string activityItemId, ActivityAssignmentStatus target, CancellationToken cancellationToken)
    {
        return await _workStateService.MutateAsync(activityItemId, workState =>
        {
            workState.ReservationId = null;
            workState.ReservedById = null;
            workState.ReservedByUsername = null;
            workState.ReservedUtc = null;
            workState.ReservationExpiresUtc = null;

            if (workState.AssignmentStatus != target && workState.CanTransitionTo(target))
            {
                workState.TransitionTo(target);
            }
        }, cancellationToken);
    }
}
