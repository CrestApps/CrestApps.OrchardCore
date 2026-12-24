using System.Text.Json;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Telemetry;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Provides the default implementation of <see cref="IActivityReservationService"/>.
/// </summary>
public sealed partial class ActivityReservationService : IActivityReservationService, IActivityReservationReclaimer, IReservationDeadlineExpirer
{
    private readonly IActivityReservationManager _reservationManager;
    private readonly IQueueItemManager _queueItemManager;
    private readonly IAgentProfileManager _agentManager;
    private readonly IAgentAvailabilityService _availabilityService;
    private readonly IActivityQueueManager _queueManager;
    private readonly IActivityQueueService _queueService;
    private readonly IInteractionManager _interactionManager;
    private readonly IContactCenterWorkStateService _workStateService;
    private readonly IContactCenterActivityWriter _activityWriter;
    private readonly IAgentStateTransitionService _stateTransitions;
    private readonly IContactCenterEventPublisher _publisher;
    private readonly IContactCenterAuditRecorder _auditRecorder;
    private readonly IProviderCommandStateService _providerCommandStateService;
    private readonly IContactCenterScopeExecutor _scopeExecutor;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ContactCenterCoordinationOptions _coordinationOptions;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityReservationService"/> class.
    /// </summary>
    /// <param name="reservationManager">The reservation manager.</param>
    /// <param name="queueItemManager">The queue item manager.</param>
    /// <param name="agentManager">The agent profile manager.</param>
    /// <param name="availabilityService">The canonical agent availability service.</param>
    /// <param name="queueManager">The queue manager.</param>
    /// <param name="queueService">The queue service used for dequeue operations.</param>
    /// <param name="interactionManager">The interaction manager.</param>
    /// <param name="workStateService">The routing-owned work state service.</param>
    /// <param name="activityWriter">The writer used to apply CRM activity lifecycle changes outside the routing transaction.</param>
    /// <param name="stateTransitions">The one place agent state is changed and recorded.</param>
    /// <param name="publisher">The Contact Center event publisher.</param>
    /// <param name="auditRecorder">The recorder that writes how each offer was settled to the audit log.</param>
    /// <param name="providerCommandStateServices">The optional durable provider-command service used for voice-specific timeout actions.</param>
    /// <param name="scopeExecutor">The executor used to wake provider-command processing after commit.</param>
    /// <param name="distributedLock">The distributed lock used to serialize agent and reservation transitions.</param>
    /// <param name="session">The YesSql session used to commit reservation state atomically.</param>
    /// <param name="clock">The clock used to stamp reservation times.</param>
    /// <param name="logger">The logger.</param>
    public ActivityReservationService(
        IActivityReservationManager reservationManager,
        IQueueItemManager queueItemManager,
        IAgentProfileManager agentManager,
        IAgentAvailabilityService availabilityService,
        IActivityQueueManager queueManager,
        IActivityQueueService queueService,
        IInteractionManager interactionManager,
        IContactCenterWorkStateService workStateService,
        IContactCenterActivityWriter activityWriter,
        IAgentStateTransitionService stateTransitions,
        IContactCenterEventPublisher publisher,
        IContactCenterAuditRecorder auditRecorder,
        IEnumerable<IProviderCommandStateService> providerCommandStateServices,
        IContactCenterScopeExecutor scopeExecutor,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        IOptions<ContactCenterCoordinationOptions> coordinationOptions,
        ILogger<ActivityReservationService> logger)
    {
        _reservationManager = reservationManager;
        _queueItemManager = queueItemManager;
        _agentManager = agentManager;
        _availabilityService = availabilityService;
        _queueManager = queueManager;
        _queueService = queueService;
        _interactionManager = interactionManager;
        _workStateService = workStateService;
        _activityWriter = activityWriter;
        _stateTransitions = stateTransitions;
        _publisher = publisher;
        _auditRecorder = auditRecorder;
        _providerCommandStateService = providerCommandStateServices.FirstOrDefault();
        _scopeExecutor = scopeExecutor;
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _coordinationOptions = coordinationOptions.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<ActivityReservation> ReserveAsync(QueueItem queueItem, AgentProfile agent, int timeoutSeconds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(queueItem);
        ArgumentNullException.ThrowIfNull(agent);

        using var activity = ContactCenterDiagnostics.StartOffer("reserve", queueItem.QueueId);

        (var activityLocker, var activityLocked) = await _distributedLock.TryAcquireLockAsync(
            GetActivityReservationLockKey(queueItem.ActivityItemId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!activityLocked)
        {
            ContactCenterDiagnostics.RecordReserve(activity, ContactCenterDiagnostics.ReserveLockTimeout, queueItem.QueueId);

            return null;
        }

        await using var acquiredActivityLock = activityLocker;

        (var agentLocker, var agentLocked) = await _distributedLock.TryAcquireLockAsync(
            GetAgentReservationLockKey(agent.ItemId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!agentLocked)
        {
            ContactCenterDiagnostics.RecordReserve(activity, ContactCenterDiagnostics.ReserveLockTimeout, queueItem.QueueId);

            return null;
        }

        await using var acquiredAgentLock = agentLocker;

        var current = await _queueItemManager.FindByIdAsync(queueItem.ItemId, cancellationToken);

        if (current is null || current.Status != QueueItemStatus.Waiting)
        {
            ContactCenterDiagnostics.RecordReserve(activity, ContactCenterDiagnostics.ReserveQueueItemGone, queueItem.QueueId);

            return null;
        }

        queueItem = current;

        // A queue item that is still Waiting has no owner, so a pending or accepted reservation still on its activity
        // is an orphan -- left by a call or an offer whose release never finished -- and it holds the activity's unique
        // claim. Left alone, the insert below violates that unique index on every cycle, and because this item is the
        // head of its queue, one orphan stops the whole queue from dialing. Cancelling the orphan frees the claim.
        if (await CancelOrphanedReservationsAsync(queueItem, agent.ItemId, cancellationToken))
        {
            // The cancellation was committed, and a session forgets every document it tracked when it commits. Saving
            // the queue item read before it would insert a second one, so it is read again.
            queueItem = await _queueItemManager.FindByIdAsync(current.ItemId, cancellationToken);

            if (queueItem is null || queueItem.Status != QueueItemStatus.Waiting)
            {
                ContactCenterDiagnostics.RecordReserve(activity, ContactCenterDiagnostics.ReserveQueueItemGone, current.QueueId);

                return null;
            }
        }

        // The availability service is the canonical authority for whether an agent may take work, and answering
        // that question already costs a read of the agent profile and a count of that agent's active
        // interactions. Reading the agent and counting again here would double the round trips this critical
        // section holds two distributed locks across, in order to re-derive a decision that already has an
        // owner. The locks carry a fixed expiration and are never renewed, so the length of this section is
        // what decides how often it outruns its lease; what makes that survivable is the version check the
        // commit below runs under, not the lease.
        // A direct-to-agent (personal line) reservation is carried under the synthetic direct-routing queue,
        // which has no queue membership to check. Its availability is evaluated directly against the named
        // agent so the offer does not require the agent to be entitled to, or signed into, any queue.
        var availability = ContactCenterConstants.IsDirectRoutingQueue(queueItem.QueueId)
            ? await _availabilityService.GetForDirectAsync(agent.ItemId, cancellationToken)
            : await _availabilityService.GetAsync(agent.ItemId, queueItem.QueueId, cancellationToken);

        if (availability?.Agent is null)
        {
            ContactCenterDiagnostics.RecordReserve(activity, ContactCenterDiagnostics.ReserveAgentUnavailable, queueItem.QueueId);

            return null;
        }

        agent = availability.Agent;

        if (!string.IsNullOrWhiteSpace(agent.ActiveReservationId))
        {
            ContactCenterDiagnostics.RecordReserve(activity, ContactCenterDiagnostics.ReserveAgentUnavailable, queueItem.QueueId);

            return null;
        }

        var now = _clock.UtcNow;
        var reservation = await _reservationManager.NewAsync(cancellationToken: cancellationToken);
        reservation.ActivityItemId = queueItem.ActivityItemId;
        reservation.QueueId = queueItem.QueueId;
        reservation.QueueItemId = queueItem.ItemId;
        reservation.DialerProfileId = queueItem.DialerProfileId;
        reservation.AgentId = agent.ItemId;
        reservation.TransitionTo(ReservationStatus.Pending);
        reservation.CreatedUtc = now;
        reservation.ExpiresUtc = now.AddSeconds(timeoutSeconds);

        await _reservationManager.CreateAsync(reservation, cancellationToken: cancellationToken);

        queueItem.TransitionTo(QueueItemStatus.Reserved);
        queueItem.ReservationId = reservation.ItemId;
        queueItem.AgentId = agent.ItemId;
        await _queueItemManager.UpdateAsync(queueItem, cancellationToken: cancellationToken);

        // Remember the state to return the agent to when this reservation ends. Available is captured
        // explicitly (rather than left to the post-call default) so an agent who takes a call returns to
        // Available even when they belong to no queue -- a direct-to-agent (personal line) agent. Without this,
        // the queue-membership-based default signs a queueless agent out after every direct call. The transient
        // in-call states are still not captured, so a second concurrent reservation cannot overwrite the real
        // return state.
        if (!agent.RequestedPresenceStatus.HasValue &&
            agent.PresenceStatus is not AgentPresenceStatus.Reserved and not AgentPresenceStatus.Busy and not AgentPresenceStatus.WrapUp)
        {
            agent.RequestedPresenceStatus = agent.PresenceStatus == AgentPresenceStatus.RequestBreak
                ? AgentPresenceStatus.Break
                : agent.PresenceStatus;

            // Captured, not asked for: returning here when the work ends is the work ending, not a request.
            agent.PresenceRequestedUtc = null;
        }

        agent.ActiveReservationId = reservation.ItemId;
        agent.LastAssignedUtc = now;

        await _stateTransitions.TransitionAsync(agent, AgentPresenceStatus.Reserved, new AgentStateChangeContext
        {
            Source = AgentStateChangeSources.Reserved,
            ReservationId = reservation.ItemId,
            InteractionId = await FindInteractionIdAsync(queueItem.ActivityItemId, cancellationToken),
            ChangedUtc = now,
        }, cancellationToken);

        await _agentManager.UpdateAsync(agent, cancellationToken: cancellationToken);

        await _workStateService.MutateAsync(queueItem.ActivityItemId, workState =>
        {
            workState.TransitionTo(ActivityAssignmentStatus.Reserved);
            workState.ReservationId = reservation.ItemId;
            workState.ReservedById = agent.UserId;
            workState.ReservedByUsername = agent.UserName;
            workState.ReservedUtc = now;
            workState.ReservationExpiresUtc = reservation.ExpiresUtc;
        }, cancellationToken);

        await PublishAsync(ContactCenterConstants.Events.QueueItemReserved, reservation, agent, ContactCenterActor.System, now, cancellationToken);
        await PublishAsync(ContactCenterConstants.Events.AgentReserved, reservation, agent, ContactCenterActor.System, now, cancellationToken);

        await CommitTransitionAsync(
            queueItem.ActivityItemId,
            agent.ItemId,
            "reservation.reserve",
            cancellationToken);

        activity?.SetTag("crestapps.contactcenter.reservation.id", reservation.ItemId);
        ContactCenterDiagnostics.RecordReserve(activity, ContactCenterDiagnostics.ReserveReserved, queueItem.QueueId);

        return reservation;
    }

    /// <summary>
    /// Cancels every pending or accepted reservation still on an activity whose queue item is waiting, so the
    /// activity's unique reservation claim is free for the reservation about to be created.
    /// </summary>
    /// <remarks>
    /// The queue item can be older than it looks: the lock lease may have run out, and a session that read the item
    /// before it waited for the lock is given that same copy again. Another writer may have reserved it since, and the
    /// reservation found here is then a live offer. Saving the queue item in the same commit as the cancellation makes
    /// its version check decide: when the item changed, nothing is written and the live reservation is kept.
    /// </remarks>
    /// <returns><see langword="true"/> when orphans were cancelled and committed, which detaches every document the session had read.</returns>
    private async Task<bool> CancelOrphanedReservationsAsync(QueueItem queueItem, string agentId, CancellationToken cancellationToken)
    {
        var orphans = await _reservationManager.GetActiveByActivityAsync(queueItem.ActivityItemId, cancellationToken);

        if (orphans is null || orphans.Count == 0)
        {
            return false;
        }

        // Before the orphans, so that a query below that flushes the session never writes a cancellation without the
        // version check.
        await _queueItemManager.UpdateAsync(queueItem, cancellationToken: cancellationToken);

        var now = _clock.UtcNow;
        var cancelled = new List<(string ReservationId, ReservationStatus Status)>(orphans.Count);

        try
        {
            foreach (var orphan in orphans)
            {
                cancelled.Add((orphan.ItemId, orphan.Status));

                orphan.TransitionTo(ReservationStatus.Canceled);
                orphan.ModifiedUtc = now;
                await _reservationManager.UpdateAsync(orphan, cancellationToken: cancellationToken);

                if (string.IsNullOrEmpty(orphan.AgentId))
                {
                    continue;
                }

                var orphanAgent = await _agentManager.FindByIdAsync(orphan.AgentId, cancellationToken);

                if (orphanAgent is not null &&
                    string.Equals(orphanAgent.ActiveReservationId, orphan.ItemId, StringComparison.Ordinal))
                {
                    await ReleaseAgentStateAsync(
                        orphanAgent,
                        orphan,
                        ResolveReleaseReason(ReservationStatus.Canceled),
                        await FindInteractionIdAsync(orphan.ActivityItemId, cancellationToken),
                        now,
                        cancellationToken);

                    await _agentManager.UpdateAsync(orphanAgent, cancellationToken: cancellationToken);
                }
            }

            // Committed now, ahead of the insert that follows, so the unique claim is free when that row is written
            // rather than relying on the order the session flushes its index updates and inserts in.
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            // The whole block, not only the commit: a query above may flush the session and lose the race there.
            RecordLostTransition(queueItem.ActivityItemId, agentId, "reservation.cancel_orphan");

            throw;
        }

        foreach (var (reservationId, status) in cancelled)
        {
            ContactCenterDiagnostics.RecordOrphanRecovered("reservation");
            _logger.LogWarning(
                "Cancelled orphaned {ReservationStatus} reservation '{ReservationId}' for waiting activity '{ActivityItemId}' so the queue can reserve it again.",
                status,
                reservationId.SanitizeLogValue(),
                queueItem.ActivityItemId.SanitizeLogValue());
        }

        return true;
    }

    /// <inheritdoc/>
    public Task<ActivityReservation> AcceptAsync(string reservationId, CancellationToken cancellationToken = default)
        => AcceptCoreAsync(reservationId, holdForDial: false, cancellationToken);

    /// <inheritdoc/>
    public Task<ActivityReservation> AcceptForDialAsync(string reservationId, CancellationToken cancellationToken = default)
        => AcceptCoreAsync(reservationId, holdForDial: true, cancellationToken);

    private async Task<ActivityReservation> AcceptCoreAsync(string reservationId, bool holdForDial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(reservationId);

        using var activity = ContactCenterDiagnostics.StartOffer(holdForDial ? "accept_for_dial" : "accept");

        (var locker, var locked) = await _distributedLock.TryAcquireLockAsync(
            GetReservationLockKey(reservationId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!locked)
        {
            return null;
        }

        await using var acquiredLock = locker;

        var reservation = await _reservationManager.FindByIdAsync(reservationId, cancellationToken);

        if (reservation is null || reservation.Status != ReservationStatus.Pending)
        {
            return null;
        }

        (var agentLocker, var agentLocked) = await _distributedLock.TryAcquireLockAsync(
            GetAgentReservationLockKey(reservation.AgentId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!agentLocked)
        {
            return null;
        }

        await using var acquiredAgentLock = agentLocker;

        // One instant for the accept, so the Busy state, the end of the queue wait and the assignment agree.
        var now = _clock.UtcNow;

        reservation.TransitionTo(ReservationStatus.Accepted);
        await _reservationManager.UpdateAsync(reservation, cancellationToken: cancellationToken);

        var queueItem = await _queueItemManager.FindByIdAsync(reservation.QueueItemId, cancellationToken);
        Interaction interaction = null;

        if (queueItem is not null)
        {
            queueItem.TransitionTo(QueueItemStatus.Assigned);
            await _queueItemManager.UpdateAsync(queueItem, cancellationToken: cancellationToken);

            // The hold music is deliberately left playing here. Accepting is not the moment the caller stops
            // waiting -- the agent is still being connected -- and stopping it now gave the caller dead air for
            // the second or more the connect takes. The accept path stops it once the agent is joined, or right
            // away for a provider that cannot tell when that happens (IContactCenterCallCommandService).

            // Their queue wait ends here, when an agent takes the call, even though the connect is still to come.
            interaction = await _interactionManager.FindByActivityIdAsync(reservation.ActivityItemId, cancellationToken);

            await _auditRecorder.RecordQueueChangeAsync(
                ContactCenterConstants.Events.CallDequeued,
                queueItem,
                interaction,
                now,
                CallLifecycleReasons.Assigned,
                cancellationToken: cancellationToken);
        }

        var agent = await _agentManager.FindByIdAsync(reservation.AgentId, cancellationToken);

        // Accepting is the agent's own act, so the Busy state and the assignment both name them.
        var acceptedBy = string.IsNullOrEmpty(agent?.UserId) ? ContactCenterActor.System : ContactCenterActor.Agent(agent.UserId);

        if (agent is not null)
        {
            agent.ActiveReservationId = null;

            // A dial accepted for the agent before the customer is called holds them Reserved: they are not on a call
            // until a person answers and they are connected, which is when the presence manager makes them Busy. Any
            // other accept is the agent taking the call, which makes them Busy now.
            if (holdForDial)
            {
                agent.DialHoldReservationId = reservation.ItemId;
            }

            await _stateTransitions.TransitionAsync(agent, holdForDial ? AgentPresenceStatus.Reserved : AgentPresenceStatus.Busy, new AgentStateChangeContext
            {
                Actor = acceptedBy,
                Source = AgentStateChangeSources.Accepted,
                ReservationId = reservation.ItemId,
                InteractionId = await FindInteractionIdAsync(reservation.ActivityItemId, cancellationToken),
                ChangedUtc = now,
            }, cancellationToken);

            await _agentManager.UpdateAsync(agent, cancellationToken: cancellationToken);
        }

        await _workStateService.MutateAsync(reservation.ActivityItemId, workState =>
        {
            workState.TransitionTo(ActivityAssignmentStatus.Assigned);
            workState.AssignedToId = agent?.UserId;
            workState.AssignedToUsername = agent?.UserName;
            workState.AssignedToUtc = now;
        }, cancellationToken);

        await PublishAsync(ContactCenterConstants.Events.QueueItemAssigned, reservation, agent, acceptedBy, now, cancellationToken);

        await CommitTransitionAsync(
            reservation.ActivityItemId,
            reservation.AgentId,
            "reservation.accept",
            cancellationToken);

        if (queueItem is not null)
        {
            ContactCenterDiagnostics.RecordQueueExit(queueItem, ContactCenterDiagnostics.QueueExitAssigned, interaction?.Channel, now);
        }

        ContactCenterDiagnostics.RecordOfferSettled(activity, ContactCenterDiagnostics.OfferAccepted, reservation, interaction?.Channel, now);

        return reservation;
    }

    /// <inheritdoc/>
    public Task<ActivityReservation> RejectAsync(string reservationId, CancellationToken cancellationToken = default)
        => RejectCoreAsync(reservationId, sendToVoicemail: false, cancellationToken);

    /// <inheritdoc/>
    public Task<ActivityReservation> RejectToVoicemailAsync(string reservationId, CancellationToken cancellationToken = default)
        => RejectCoreAsync(reservationId, sendToVoicemail: true, cancellationToken);

    private async Task<ActivityReservation> RejectCoreAsync(string reservationId, bool sendToVoicemail, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(reservationId);

        using var activity = ContactCenterDiagnostics.StartOffer(sendToVoicemail ? "reject_to_voicemail" : "reject");

        (var locker, var locked) = await _distributedLock.TryAcquireLockAsync(
            GetReservationLockKey(reservationId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!locked)
        {
            return null;
        }

        await using var acquiredLock = locker;

        var reservation = await _reservationManager.FindByIdAsync(reservationId, cancellationToken);

        // Only a ringing offer can be sent to voicemail; an accepted one is already the agent's call. A reservation
        // that is no longer pending was settled by an earlier request, so a repeat never sends the caller twice.
        if (reservation is null ||
            (reservation.Status is not ReservationStatus.Pending &&
             (sendToVoicemail || reservation.Status is not ReservationStatus.Accepted)))
        {
            return null;
        }

        var settlement = await ReleaseAsync(reservation, ReservationStatus.Rejected, cancellationToken, sendToVoicemail);

        await CommitTransitionAsync(
            reservation.ActivityItemId,
            reservation.AgentId,
            "reservation.reject",
            cancellationToken);

        RecordSettlement(activity, reservation, settlement);

        return reservation;
    }

    /// <inheritdoc/>
    public async Task<ActivityReservation> CancelAsync(string reservationId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(reservationId);

        using var activity = ContactCenterDiagnostics.StartOffer("cancel");

        (var locker, var locked) = await _distributedLock.TryAcquireLockAsync(
            GetReservationLockKey(reservationId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!locked)
        {
            return null;
        }

        await using var acquiredLock = locker;

        var reservation = await _reservationManager.FindByIdAsync(reservationId, cancellationToken);

        if (reservation is null || reservation.Status != ReservationStatus.Pending)
        {
            return null;
        }

        var settlement = await ReleaseAsync(reservation, ReservationStatus.Canceled, cancellationToken);

        await CommitTransitionAsync(
            reservation.ActivityItemId,
            reservation.AgentId,
            "reservation.cancel",
            cancellationToken);

        RecordSettlement(activity, reservation, settlement);

        return reservation;
    }

    /// <inheritdoc/>
    public async Task<ActivityReservation> CompensateAsync(
        string reservationId,
        bool removeFromQueue,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(reservationId);

        using var activity = ContactCenterDiagnostics.StartOffer("compensate");

        (var locker, var locked) = await _distributedLock.TryAcquireLockAsync(
            GetReservationLockKey(reservationId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!locked)
        {
            return null;
        }

        await using var acquiredLock = locker;

        var reservation = await _reservationManager.FindByIdAsync(reservationId, cancellationToken);

        if (reservation is null ||
            reservation.Status is not ReservationStatus.Pending and not ReservationStatus.Accepted)
        {
            return null;
        }

        (var agentLocker, var agentLocked) = await _distributedLock.TryAcquireLockAsync(
            GetAgentReservationLockKey(reservation.AgentId),
            _coordinationOptions.ReservationLockTimeout,
            _coordinationOptions.ReservationLockExpiration);

        if (!agentLocked)
        {
            return null;
        }

        await using var acquiredAgentLock = agentLocker;

        var activeAgentReservations = await _reservationManager.GetActiveByAgentAsync(
            reservation.AgentId,
            cancellationToken);
        var hasNewerAgentWork = activeAgentReservations.Any(candidate =>
            !string.Equals(candidate.ItemId, reservation.ItemId, StringComparison.Ordinal));
        var now = _clock.UtcNow;
        var wasAccepted = reservation.Status == ReservationStatus.Accepted;
        reservation.TransitionTo(ReservationStatus.Canceled);

        // This is the age settled reservations are purged by. Without it the row is never selected by retention.
        reservation.ModifiedUtc = now;

        await _reservationManager.UpdateAsync(reservation, cancellationToken: cancellationToken);

        var queueItem = await _queueItemManager.FindByIdAsync(reservation.QueueItemId, cancellationToken);

        if (queueItem is not null &&
            string.Equals(queueItem.ReservationId, reservation.ItemId, StringComparison.Ordinal))
        {
            queueItem.ReservationId = null;
            queueItem.AgentId = null;

            if (removeFromQueue)
            {
                await _queueService.DequeueAsync(queueItem, QueueItemStatus.Removed, cancellationToken);
            }
            else
            {
                queueItem.TransitionTo(QueueItemStatus.Waiting);
                await _queueItemManager.UpdateAsync(queueItem, cancellationToken: cancellationToken);
            }
        }

        var agent = await _agentManager.FindByIdAsync(reservation.AgentId, cancellationToken);
        var agentReleased = false;
        var ownsPendingReservation = !wasAccepted &&
            agent?.PresenceStatus == AgentPresenceStatus.Reserved &&
            string.Equals(agent.ActiveReservationId, reservation.ItemId, StringComparison.Ordinal);
        var ownsAcceptedReservation = wasAccepted &&
            ((agent?.PresenceStatus == AgentPresenceStatus.Busy &&
                (string.Equals(agent.ActiveReservationId, reservation.ItemId, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(agent.ActiveReservationId))) ||
            // A dial accepted for the agent holds them Reserved until they are connected.
            (agent?.PresenceStatus == AgentPresenceStatus.Reserved &&
                string.Equals(agent.DialHoldReservationId, reservation.ItemId, StringComparison.Ordinal)));

        // An agent whose own reservation this is cannot hold newer work: a reservation is only made for an agent who
        // has none. Any other active reservation is then a leftover whose call ended without settling it, and letting
        // it block the release stranded the agent in Reserved for good: every suppressed power-dial attempt after a
        // missed hang-up left the agent unroutable, while their phone still read Available.
        var ownsThisReservation = string.Equals(agent?.ActiveReservationId, reservation.ItemId, StringComparison.Ordinal);

        if (agent is not null &&
            (ownsThisReservation || !hasNewerAgentWork) &&
            (ownsPendingReservation || ownsAcceptedReservation))
        {
            if (hasNewerAgentWork && _logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning(
                    "Released agent '{AgentId}' from compensated reservation '{ReservationId}' although they still hold {Count} other active reservation(s), which are leftovers whose calls ended without settling them.",
                    reservation.AgentId.SanitizeLogValue(),
                    reservation.ItemId.SanitizeLogValue(),
                    activeAgentReservations.Count - 1);
            }

            await ReleaseAgentStateAsync(
                agent,
                reservation,
                AgentReleaseReasons.Compensated,
                await FindInteractionIdAsync(reservation.ActivityItemId, cancellationToken),
                now,
                cancellationToken);

            await _agentManager.UpdateAsync(agent, cancellationToken: cancellationToken);
            agentReleased = true;
        }

        await _workStateService.MutateAsync(reservation.ActivityItemId, workState =>
        {
            if (!string.Equals(workState.ReservationId, reservation.ItemId, StringComparison.Ordinal))
            {
                return;
            }

            workState.TransitionTo(removeFromQueue
                ? ActivityAssignmentStatus.Released
                : ActivityAssignmentStatus.Available);
            workState.ReservationId = null;
            workState.ReservedById = null;
            workState.ReservedByUsername = null;
            workState.ReservedUtc = null;
            workState.ReservationExpiresUtc = null;
            workState.AssignedToId = null;
            workState.AssignedToUsername = null;
            workState.AssignedToUtc = null;
        }, cancellationToken);

        if (agentReleased)
        {
            await PublishAsync(ContactCenterConstants.Events.AgentReleased, reservation, agent, ContactCenterActor.System, now, cancellationToken);
        }

        // An accepted offer was already settled when the agent took it; only one still ringing is withdrawn here.
        if (!wasAccepted)
        {
            await RecordOfferSettledAsync(reservation, interaction: null, agent, now, CallLifecycleReasons.Compensated, cancellationToken);
        }

        await CommitTransitionAsync(
            reservation.ActivityItemId,
            reservation.AgentId,
            "reservation.compensate",
            cancellationToken);

        // An accepted offer was already counted when the agent took it; only one still ringing is withdrawn here.
        if (!wasAccepted)
        {
            ContactCenterDiagnostics.RecordOfferSettled(activity, ContactCenterDiagnostics.OfferCancelled, reservation, channel: null, now);
        }

        return reservation;
    }

    /// <summary>
    /// Publishes one of the reservation's routing events.
    /// </summary>
    /// <remarks>
    /// The agent is what the event is about, carried in the payload; the actor is who made the change. Routing
    /// reserves and releases on its own, so only an accept names the agent as its actor.
    /// </remarks>
    private Task PublishAsync(
        string eventType,
        ActivityReservation reservation,
        AgentProfile agent,
        ContactCenterActor actor,
        DateTime occurredUtc,
        CancellationToken cancellationToken)
    {
        var interactionEvent = new InteractionEvent
        {
            EventType = eventType,
            AggregateType = nameof(ActivityReservation),
            AggregateId = reservation.ItemId,
            ActorId = actor.Id ?? ContactCenterConstants.SystemActor,
            ActorType = actor.Type,
            SourceComponent = ContactCenterConstants.Components.Queues,
            OccurredUtc = occurredUtc,
        };

        interactionEvent.SetData(new OfferLifecycleEventData
        {
            ReservationId = reservation.ItemId,
            ActivityItemId = reservation.ActivityItemId,
            QueueId = reservation.QueueId,
            AgentId = reservation.AgentId,
            UserId = agent?.UserId,
        });

        return _publisher.PublishAsync(interactionEvent, cancellationToken);
    }

    private static string GetAgentReservationLockKey(string agentId)
        => ActivityReservationLockKeys.ForAgent(agentId);

    private static string GetActivityReservationLockKey(string activityItemId)
        => ActivityReservationLockKeys.ForActivity(activityItemId);

    private static string GetReservationLockKey(string reservationId)
        => ActivityReservationLockKeys.ForReservation(reservationId);
}
