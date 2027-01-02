using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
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

    private static readonly VoiceCallState[] _liveStates =
    [
        VoiceCallState.Planned,
        VoiceCallState.Dialing,
        VoiceCallState.Ringing,
        VoiceCallState.Connected,
        VoiceCallState.OnHold,
        VoiceCallState.Ending,
    ];

    private readonly Dictionary<string, string> _brokenBefore = new(StringComparer.Ordinal);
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

    private bool IsQuiet => _quietSinceUtc is { } since && UtcNow - since >= _quietFor;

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
            var newDecisions = newLegs.Select(leg => leg.DecisionId).OfType<string>().ToArray();
            _checkedLegs = Carrier.Legs.Count;
            _maximumWrapUp = _maximumWrapUp > TimeSpan.Zero
                ? _maximumWrapUp
                : services.GetRequiredService<IOptions<AgentAvailabilityOptions>>().Value.MaximumWrapUpDuration;

            return new WorldView
            {
                NowUtc = UtcNow,
                HasEnded = hasEnded,
                MaximumWrapUp = _maximumWrapUp,
                IsPaced = _scenario.Settings.Mode != DialerMode.Preview,
                DetectsMachines = _scenario.Settings.DetectsMachines,
                Legs = Carrier.Legs,
                NewLegs = newLegs,
                HeldLocks = _site.Lock.HeldKeys,
                Agents = await ListAsync(session.Query<AgentProfile, AgentProfileIndex>(index => index.PresenceStatus != AgentPresenceStatus.Offline, collection: collection), cancellationToken),
                Reservations = await ListAsync(session.Query<ActivityReservation, ActivityReservationIndex>(index => index.Status == ReservationStatus.Pending, collection: collection), cancellationToken),
                QueueItems = await ListAsync(session.Query<QueueItem, QueueItemIndex>(
                    index => index.Status == QueueItemStatus.Waiting || index.Status == QueueItemStatus.Reserved || index.Status == QueueItemStatus.Assigned,
                    collection: collection), cancellationToken),
                Sessions = await ListAsync(session.Query<CallSession, CallSessionIndex>(index => index.State.IsIn(_liveStates), collection: collection), cancellationToken),
                Interactions = hasEnded ? await ListAsync(session.Query<Interaction, InteractionIndex>(collection: collection), cancellationToken) : [],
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

    private static async Task<IReadOnlyList<T>> ListAsync<T>(IQuery<T> query, CancellationToken cancellationToken)
        where T : class
        => [.. await query.ListAsync(cancellationToken)];
}
