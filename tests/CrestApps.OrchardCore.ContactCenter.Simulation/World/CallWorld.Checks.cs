using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

public sealed partial class CallWorld
{
    // Long enough for everything that looks again after a while, such as a call the carrier never reported the end of.
    private static readonly TimeSpan _quietFor = TimeSpan.FromMinutes(8);

    private static readonly TimeSpan _recoveryFor = TimeSpan.FromMinutes(45);

    private static readonly VoiceCallState[] _liveStates =
    [
        VoiceCallState.Planned,
        VoiceCallState.Dialing,
        VoiceCallState.Ringing,
        VoiceCallState.Connected,
        VoiceCallState.OnHold,
        VoiceCallState.Ending,
    ];

    private static readonly InteractionStatus[] _settled = [InteractionStatus.Ended, InteractionStatus.Failed];

    private TimeSpan _maximumWrapUp;
    private DateTime? _quietSinceUtc;
    private int _checkedLegs;
    private int _pendingOperations;

    /// <summary>
    /// Gets or sets what is checked.
    /// </summary>
    public IReadOnlyList<ICallInvariant> Invariants { get; set; } = CallInvariants.Create();

    /// <summary>
    /// Gets the last moment that was looked at.
    /// </summary>
    public WorldView View { get; private set; }

    private async Task ObserveAsync(CancellationToken cancellationToken)
    {
        View = await ReadAsync(hasEnded: false, cancellationToken);
        Check();
        ShowScreens(View);

        // Calls, offers and agents in the middle of something keep a run going. Work that waits doesn't: it may wait for a day.
        var isBusy = _pendingOperations > 0 ||
            View.Legs.Any(leg => leg.IsLive) ||
            View.Sessions.Count > 0 ||
            View.Reservations.Any(offer => offer.Status == ReservationStatus.Pending) ||
            View.Agents.Any(agent => agent.PresenceStatus is AgentPresenceStatus.Reserved or AgentPresenceStatus.Busy or AgentPresenceStatus.WrapUp);

        _quietSinceUtc = isBusy ? null : _quietSinceUtc ?? UtcNow;
    }

    // A record that was left behind is found by a task that waits long enough to be sure, so a run with one waits for it.
    private async Task<bool> IsQuietAsync(CancellationToken cancellationToken)
        => _quietSinceUtc is { } since &&
            UtcNow - since >= _quietFor &&
            (UtcNow - since >= _recoveryFor || !await HasLooseRecordAsync(cancellationToken));

    private Task<bool> HasLooseRecordAsync(CancellationToken cancellationToken)
        => _site.InScopeAsync(async services =>
        {
            var activities = await ListAsync(services.GetRequiredService<ISession>().Query<OmnichannelActivity, OmnichannelActivityIndex>(
                index => index.CampaignId == SimulatedContactCenter.CampaignId,
                collection: OmnichannelConstants.CollectionName), cancellationToken);

            return NoRecordIsLost.GetLost(activities, View.QueueItems, UtcNow).Any();
        });

    private async Task FinishAsync(CancellationToken cancellationToken)
    {
        View = await ReadAsync(hasEnded: true, cancellationToken);
        Check();
    }

    private void Check()
    {
        foreach (var invariant in Invariants)
        {
            foreach (var message in invariant.Check(View))
            {
                Break(invariant.Id, message);
            }
        }
    }

    private Task<WorldView> ReadAsync(bool hasEnded, CancellationToken cancellationToken)
        => _site.InScopeAsync(async services =>
        {
            const string collection = ContactCenterStorage.CollectionName;
            var session = services.GetRequiredService<ISession>();
            var newLegs = Carrier.Legs.Skip(_checkedLegs).ToArray();
            await FindDecisionsAsync(session, newLegs, cancellationToken);
            var newDecisions = newLegs.Select(leg => leg.DecisionId).OfType<string>().ToArray();
            _checkedLegs = Carrier.Legs.Count;
            _maximumWrapUp = _maximumWrapUp > TimeSpan.Zero
                ? _maximumWrapUp
                : services.GetRequiredService<IOptions<AgentAvailabilityOptions>>().Value.MaximumWrapUpDuration;

            return new WorldView
            {
                NowUtc = UtcNow,
                HasEnded = hasEnded,
                IsCarrierReachable = Carrier.IsReachable,
                MaximumWrapUp = _maximumWrapUp,
                IsPaced = _scenario.Settings.Mode != DialerMode.Preview,
                DetectsMachines = _scenario.Settings.DetectsMachines,
                Legs = Carrier.Legs,
                NewLegs = newLegs,
                Stops = _stops,
                Agreements = _agreements,
                Sells = _scenario.Settings.Sells,
                MaximumAbandonedPercent = SimulatedContactCenter.MaximumAbandonedPercent,
                HeldLocks = _site.Lock.HeldKeys,
                Agents = await ListAsync(session.Query<AgentProfile, AgentProfileIndex>(index => index.PresenceStatus != AgentPresenceStatus.Offline, collection: collection), cancellationToken),
                Reservations = await ListAsync(session.Query<ActivityReservation, ActivityReservationIndex>(index => index.Status == ReservationStatus.Pending, collection: collection), cancellationToken),
                QueueItems = await ListAsync(session.Query<QueueItem, QueueItemIndex>(
                    index => index.Status == QueueItemStatus.Waiting || index.Status == QueueItemStatus.Reserved || index.Status == QueueItemStatus.Assigned,
                    collection: collection), cancellationToken),
                Sessions = await ListAsync(session.Query<CallSession, CallSessionIndex>(index => index.State.IsIn(_liveStates), collection: collection), cancellationToken),
                Interactions = await ListAsync(hasEnded
                    ? session.Query<Interaction, InteractionIndex>(collection: collection)
                    : session.Query<Interaction, InteractionIndex>(index => index.Status.IsNotIn(_settled), collection: collection), cancellationToken),
                Activities = hasEnded ? await ListAsync(session.Query<OmnichannelActivity, OmnichannelActivityIndex>(
                    index => index.CampaignId == SimulatedContactCenter.CampaignId,
                    collection: OmnichannelConstants.CollectionName), cancellationToken) : [],
                Decisions = newDecisions.Length > 0
                    ? await ListAsync(session.Query<OutboundDecisionRecord, OutboundDecisionIndex>(
                        index => index.ItemId.IsIn(newDecisions),
                        collection: OutboundRulesConstants.CollectionName), cancellationToken)
                    : [],
            };
        });

    // A real carrier isn't told which decision a call was placed with, so it is looked up: the newest one that allowed a call to
    // the number, and that no other call was placed with.
    private async Task FindDecisionsAsync(ISession session, IEnumerable<SimulatedLeg> legs, CancellationToken cancellationToken)
    {
        foreach (var leg in legs.Where(leg => leg.DecisionId is null && leg.Kind is LegKind.Customer or LegKind.Transfer))
        {
            var decisions = await ListAsync(session.Query<OutboundDecisionRecord, OutboundDecisionIndex>(
                index => index.Destination == leg.Party && index.Outcome == (int)OutboundOutcome.Allowed,
                collection: OutboundRulesConstants.CollectionName), cancellationToken);

            leg.DecisionId = decisions
                .OrderByDescending(decision => decision.DecidedUtc)
                .FirstOrDefault(decision => decision.DecidedUtc <= leg.CreatedUtc && !Carrier.Legs.Any(other => other.Kind == leg.Kind && other.DecisionId == decision.ItemId))
                ?.ItemId;
        }
    }

    private static async Task<IReadOnlyList<T>> ListAsync<T>(IQuery<T> query, CancellationToken cancellationToken)
        where T : class
        => [.. await query.ListAsync(cancellationToken)];
}
