using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Reports.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Explains why an agent is not receiving calls.
/// </summary>
internal sealed class ExplainAgentNoCallsTool : ContactCenterAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "contactCenterExplainAgentNoCalls";

    private const int DefaultLookbackHours = 12;
    private const int MaxLookbackHours = 72;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "agent": { "type": "string", "description": "The agent: user name, display name or agent id, for example 'OdayAyoub'." },
            "queueOrCampaign": { "type": "string", "description": "Optional. Only explain this queue or campaign, by name or id." },
            "lookbackHours": { "type": "integer", "description": "How many hours of offers and routing decisions to read. Default 12, at most 72." }
          },
          "required": ["agent"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Explains why a contact center agent is not receiving calls or preview offers. Checks the queues and campaigns they are signed in to, their presence, live session and capacity, any held reservation or unfinished activity that blocks new offers, what each queue would offer them right now, and their recent offers, routing decisions and suppressions. Returns findings ordered by likelihood and a verdict. Answer only from the findings.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, ToolClock times, CancellationToken cancellationToken)
    {
        // The policy found the agent among the ones the caller may be told about. Without it, nobody was checked for.
        if (arguments.GetAuthorizedRecord<AgentProfile>() is not { } agent)
        {
            return Error("Say which agent to explain: their user name, display name or agent id.");
        }

        var lookback = TimeSpan.FromHours(Math.Clamp(ReadInt(arguments, "lookbackHours") ?? DefaultLookbackHours, 1, MaxLookbackHours));
        var queueText = Read(arguments, "queueOrCampaign");
        var overseen = await ContactCenterLookups.OverseenAsync(services, user, AgentAvailabilityDiagnostics.GetQueueIds(agent), cancellationToken);
        string queueFilter = null;

        if (queueText is not null)
        {
            var found = await ContactCenterLookups.FindOverseenQueueIdsAsync(services, user, queueText, cancellationToken);

            queueFilter = found.Count == 1 ? found[0] : queueText;
        }

        var reading = await services.GetRequiredService<AgentAvailabilityReader>().ReadAsync([agent], overseen, cancellationToken);
        var diagnosis = reading.Diagnoses[0];
        var now = reading.NowUtc;
        var from = now - lookback;

        var interactions = services.GetRequiredService<IInteractionManager>();
        var active = await interactions.GetActiveByAgentIdsAsync([agent.ItemId], cancellationToken) ?? [];
        var wrapUps = await interactions.GetPendingWrapUpsByAgentAsync(agent.ItemId, cancellationToken) ?? [];
        var held = (await services.GetRequiredService<IActivityReservationManager>().GetActiveByAgentAsync(agent.ItemId, cancellationToken) ?? [])
            .Where(reservation => !reservation.IsResolved)
            .ToArray();
        var offered = (await services.GetRequiredService<IInteractionEventStore>()
            .GetByAggregateWindowAsync(nameof(ActivityReservation), Reports.Services.CallHandlingMetrics.OfferEventTypes, null, from, now, cancellationToken) ?? [])
            .Select(offerEvent => (Event: offerEvent, Data: ReadOffer(offerEvent)))
            .Where(offer => offer.Data is not null && string.Equals(offer.Data.AgentId, agent.ItemId, StringComparison.Ordinal))
            .ToArray();
        var workOverseen = await ContactCenterLookups.OverseenAsync(
            services,
            user,
            active.Concat(wrapUps).Select(interaction => interaction.QueueId)
                .Concat(held.Select(reservation => reservation.QueueId))
                .Concat(offered.Select(offer => offer.Data.QueueId)),
            cancellationToken);

        // Everything the agent holds keeps them from more work, so all of it is counted. Only the work the person may see is
        // named, by the rule the roster uses: a queue it is in or, for work in no queue, a queue the agent is signed in to.
        var agentQueueIds = AgentAvailabilityDiagnostics.GetSignedInQueueIds(agent).ToArray();

        bool MayName(string queueId)
            => string.IsNullOrWhiteSpace(queueId) ? agentQueueIds.Any(overseen.Contains) : workOverseen.Contains(queueId);

        AgentOpenWork Describe(Interaction interaction, bool awaitingWrapUp)
        {
            var named = MayName(interaction.QueueId);

            return new AgentOpenWork(named ? interaction.ItemId : null, named ? interaction.ActivityItemId : null, interaction.Status.ToString(), interaction.StartedUtc ?? interaction.CreatedUtc, awaitingWrapUp, interaction.Channel.ToString());
        }

        var open = new Dictionary<string, AgentOpenWork>(StringComparer.Ordinal);

        foreach (var interaction in active)
        {
            open[interaction.ItemId] = Describe(interaction, awaitingWrapUp: false);
        }

        foreach (var interaction in wrapUps)
        {
            open[interaction.ItemId] = Describe(interaction, awaitingWrapUp: true);
        }

        var reservations = held
            .Select(reservation => MayName(reservation.QueueId)
                ? new AgentReservation(reservation.ItemId, reservation.ActivityItemId, reservation.QueueId, reservation.Status.ToString(), reservation.CreatedUtc, reservation.ExpiresUtc)
                : new AgentReservation(null, null, null, reservation.Status.ToString(), reservation.CreatedUtc, reservation.ExpiresUtc))
            .ToArray();

        var offers = offered
            .Select(offer => MayName(offer.Data.QueueId)
                ? new AgentOffer(offer.Event.EventType, offer.Data.ReservationId, offer.Data.ActivityItemId, offer.Data.QueueId, offer.Data.RingSeconds, offer.Data.Reason, offer.Event.OccurredUtc)
                : new AgentOffer(offer.Event.EventType, null, null, null, offer.Data.RingSeconds, offer.Data.Reason, offer.Event.OccurredUtc))
            .ToArray();

        var decisions = (await services.GetRequiredService<IDialerDecisionLog>().GetEntriesAsync(
            new DialerDecisionLogQuery { AgentId = agent.ItemId, FromUtc = from },
            cancellationToken) ?? [])
            .OrderByDescending(entry => entry.LastSeenUtc)
            .Take(DecisionPatterns.MaxEntries)
            .Select(entry => new AgentDecision(
                entry.EventType == ContactCenterConstants.Events.DialSuppressed ? "Suppression" : "Routing",
                DecisionPatterns.NameOf(entry.Reason),
                entry.ActivityItemId,
                entry.QueueId,
                entry.OccurrenceCount,
                entry.LastSeenUtc))
            .ToArray();

        var analysis = AgentCallAnalyzer.Analyze(new AgentCallFacts(
            diagnosis,
            [.. open.Values],
            reservations,
            offers,
            decisions,
            now,
            lookback,
            queueFilter,
            overseen), times);

        var visibleQueues = diagnosis.Queues.Where(queue => overseen.Contains(queue.QueueId)).ToArray();

        return new
        {
            nowUtc = now,
            times.TimeZone,
            verdict = analysis.Verdict,
            agent = new
            {
                id = agent.ItemId,
                userName = agent.UserName,
                displayName = agent.DisplayName,
                presence = agent.PresenceStatus.ToString(),
                presenceReason = agent.PresenceReason,
                presenceSinceUtc = agent.PresenceChangedUtc,
                maxConcurrentInteractions = agent.MaxConcurrentInteractions,
                lastOfferedUtc = agent.LastAssignedUtc,
                agent.LastWorkCompletedUtc,
                callsToday = diagnosis.CallsToday,
            },
            session = new { live = diagnosis.SessionLive, diagnosis.HasSession, diagnosis.LastHeartbeatUtc },
            findings = analysis.Findings,
            queues = Limit(visibleQueues.Select(queue => new
            {
                queue.QueueId,
                queue.Name,
                type = queue.IsCampaign ? "campaign" : "queue",
                queue.Entitled,
                queue.SignedIn,
                queue.WaitingCount,
                eligibleNow = queue.Eligible,
                blocker = queue.Blocker.ToString(),
                gate = queue.Gate.ToString(),
                queue.NextInLine,
                routingReasons = queue.RoutingReasons,
            })),
            lookback = $"{lookback.TotalHours:0} hours",
        };
    }

    private static OfferLifecycleEventData ReadOffer(InteractionEvent offerEvent)
    {
        try
        {
            return offerEvent.GetData<OfferLifecycleEventData>();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
