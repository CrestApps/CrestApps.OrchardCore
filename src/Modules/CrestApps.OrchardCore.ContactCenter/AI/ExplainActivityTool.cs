using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.ContactCenter.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Explains one activity: its status, owner or reservation, queue item, dialer profile, destination, why it is or is not
/// dialable and the dialer's latest decisions about it.
/// </summary>
/// <remarks>
/// The tool changes nothing, but it is registered as one that reaches outside the site: the dialer's compliance gate asks
/// the national do-not-call registries the site uses, which sends them the contact's number and can be billed.
/// </remarks>
internal sealed class ExplainActivityTool : ContactCenterAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "contactCenterExplainActivity";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "activityId": { "type": "string", "description": "The activity (record) id to explain." }
          },
          "required": ["activityId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Explains one contact center activity (a record to call): its status, who owns or has reserved it, its queue item, its dialer profile, its channel and destination, why it is or is not dialable right now, whether an empty channel is covered by the contact's number, and the dialer's last decisions about it. Never changes the activity, but can send the contact's number to the national do-not-call registries the site checks. Answer only from the result.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, ToolClock times, CancellationToken cancellationToken)
    {
        // The policy read the activity and checked that the caller oversees it. Without it, nobody was checked for.
        if (arguments.GetAuthorizedRecord<ActivityWork>() is not { } work)
        {
            return Error("Say which activity to explain: its activity id.");
        }

        var (activity, newestItem, held, interaction) = work;

        // The newest queue item is kept after the work left the queue. A finished one holds the activity in no queue.
        var queueItem = newestItem is { IsSettled: false } ? newestItem : null;
        var names = await ContactCenterLookups.ReadQueueNamesAsync(services, cancellationToken);
        var campaignQueueId = string.IsNullOrEmpty(activity.CampaignId) ? null : ContactCenterConstants.CampaignQueue.CreateId(activity.CampaignId);
        var now = services.GetRequiredService<IClock>().UtcNow;
        var reservations = held
            .Select(reservation => new AgentReservation(reservation.ItemId, reservation.ActivityItemId, reservation.QueueId, reservation.Status.ToString(), reservation.CreatedUtc, reservation.ExpiresUtc))
            .ToArray();

        // A record is in the queues of its campaign, its queue item and its reservations. Only the ones the person oversees
        // are named; another stays an id.
        var queueIds = reservations.Select(reservation => reservation.QueueId).Append(queueItem?.QueueId).Append(campaignQueueId);
        var overseen = await ContactCenterLookups.OverseenAsync(services, user, queueIds.Where(id => !string.IsNullOrEmpty(id)), cancellationToken);
        var overseesCampaign = campaignQueueId is null || overseen.Contains(campaignQueueId);
        var isPending = Core.Services.ActivityProgressTally.IsPending(activity.Status);
        var classifier = services.GetRequiredService<DialerRecordClassifier>();
        var profileId = queueItem?.DialerProfileId ?? activity.DialerProfileId;
        var profile = await classifier.ReadProfileAsync(profileId, cancellationToken);

        var isAutomated = activity.InteractionType == ActivityInteractionType.Automated;
        DispatchBlockerReading blocker = null;

        if (isPending && !isAutomated && !string.IsNullOrEmpty(activity.CampaignId))
        {
            var verdicts = await classifier.ClassifyAsync(
                [new DialerRecordInput(activity.ItemId, queueItem is not null, queueItem?.DialerProfileId, activity.DialerProfileId)],
                now,
                cancellationToken);

            if (verdicts.TryGetValue(activity.ItemId, out var verdict))
            {
                blocker = new DispatchBlockerReading(verdict.Blocker, verdict.DueUtc);
            }
        }

        // A stored queue can be turned off or closed by its business hours, which holds back everything that waits in it.
        Core.Models.Dispatch.DispatchBlocker? queueBlocker = null;

        if (queueItem is { Status: QueueItemStatus.Waiting } && !ContactCenterConstants.IsCampaignQueue(queueItem.QueueId))
        {
            var diagnoses = await services.GetRequiredService<IDialerDispatchDiagnosticsService>().DiagnoseAsync([queueItem.QueueId], cancellationToken);

            queueBlocker = diagnoses.Count > 0 ? diagnoses[0].QueueBlocker : null;
        }

        ActivityEligibility eligibility = null;

        // The compliance gate is asked exactly as the dialer asks it. It fills in the contact's current number on the object
        // it is given, in memory only; the number is put back so nothing is changed.
        if (isPending && profile is not null && services.GetService<IDialerEligibilityService>() is { } eligibilityService)
        {
            var storedDestination = activity.PreferredDestination;

            try
            {
                var result = await eligibilityService.EvaluateAsync(new DialerEligibilityContext { Profile = profile, Activity = activity, IsPreview = true }, cancellationToken);
                var resolved = string.IsNullOrEmpty(storedDestination) && !string.IsNullOrEmpty(activity.PreferredDestination);

                eligibility = new ActivityEligibility(
                    result.IsEligible,
                    result.IsEligible ? null : result.Reason.ToString(),
                    result.Description,
                    resolved,
                    resolved ? Last4(activity.PreferredDestination) : null);
            }
            finally
            {
                activity.PreferredDestination = storedDestination;
            }
        }

        var decisions = (await services.GetRequiredService<IDialerDecisionLog>().GetEntriesAsync(
            new DialerDecisionLogQuery { ActivityItemId = activity.ItemId, FromUtc = now.AddDays(-7) },
            cancellationToken) ?? [])
            .OrderByDescending(entry => entry.LastSeenUtc)
            .Take(20)
            .Select(entry => new ActivityDecision(
                entry.EventType == ContactCenterConstants.Events.DialSuppressed ? "Suppression" : "Routing",
                DecisionPatterns.NameOf(entry.Reason),
                entry.OccurrenceCount,
                entry.LastSeenUtc))
            .ToArray();

        var facts = new ActivityFacts
        {
            ActivityId = activity.ItemId,
            Status = activity.Status.ToString(),
            IsPending = isPending,
            IsAutomated = isAutomated,
            TerminalReasonCode = activity.TerminalReasonCode,
            Channel = activity.Channel,
            HasStoredDestination = !string.IsNullOrEmpty(activity.PreferredDestination),
            StoredDestinationLast4 = Last4(activity.PreferredDestination),
            CampaignId = activity.CampaignId,
            CampaignName = campaignQueueId is not null && overseesCampaign ? names.GetValueOrDefault(campaignQueueId) : null,
            DialerProfileId = profileId,
            DialerProfileName = overseesCampaign ? profile?.Name : null,
            DialerMode = profile?.Mode.ToString(),
            DialerProfileEnabled = profile?.Enabled,
            AssignedToUserName = string.IsNullOrEmpty(activity.AssignedToId) ? null : activity.AssignedToUsername ?? activity.AssignedToId,
            ReservedByUserName = activity.ReservedByUsername,
            ReservationExpiresUtc = activity.ReservationExpiresUtc,
            Attempts = activity.Attempts,
            MaxAttempts = activity.MaxAttempts,
            ScheduledUtc = activity.ScheduledUtc,
            QueueItem = queueItem is null ? null : new ActivityQueueItem(queueItem.ItemId, queueItem.QueueId, queueItem.Status.ToString(), queueItem.DialerProfileId, queueItem.AgentId, queueItem.EnqueuedUtc),
            Reservations = reservations,
            LastInteraction = interaction is null ? null : new ActivityInteraction(
                interaction.ItemId,
                interaction.Status.ToString(),
                interaction.AgentId,
                interaction.CreatedUtc,
                interaction.EndedUtc,
                interaction.IsSettled,
                interaction.WrapUpStartedUtc.HasValue && !interaction.WrapUpCompletedUtc.HasValue),
            Blocker = blocker?.Blocker,
            BlockerDueUtc = blocker?.DueUtc,
            QueueBlocker = queueBlocker,
            Eligibility = eligibility,
            Decisions = decisions,
            QueueNames = names.Where(pair => overseen.Contains(pair.Key)).ToDictionary(StringComparer.OrdinalIgnoreCase),
            NowUtc = now,
        };

        var analysis = ActivityAnalyzer.Analyze(facts, times);

        return new
        {
            nowUtc = now,
            times.TimeZone,
            verdict = analysis.Verdict,
            activity = new
            {
                id = activity.ItemId,
                status = facts.Status,
                interactionType = activity.InteractionType.ToString(),
                channel = string.IsNullOrWhiteSpace(activity.Channel) ? "(empty)" : activity.Channel,
                hasOwnNumber = facts.HasStoredDestination,
                numberEndsWith = facts.StoredDestinationLast4,
                campaign = facts.CampaignName ?? facts.CampaignId,
                activity.ScheduledUtc,
                attemptNumber = activity.Attempts,
                maxAttempts = activity.MaxAttempts,
                assignedTo = facts.AssignedToUserName,
                reservedBy = activity.ReservedByUsername,
                activity.ReservationExpiresUtc,
                terminalReason = activity.TerminalReasonCode,
                activity.CreatedUtc,
            },

            // The profile is how the campaign is dialed, so it is shown with the campaign.
            dialerProfile = profile is null || !overseesCampaign ? null : new { id = profile.ItemId, profile.Name, mode = profile.Mode.ToString(), profile.Enabled },
            queueItem = facts.QueueItem,
            findings = analysis.Findings,
        };
    }

    private static string Last4(string number)
    {
        // Only the tail is shown, so the digits are read through the shared comparison key rather than a second
        // normalization of the number.
        var digits = PhoneNumberComparisonKey.For(default, number);

        return digits.Length >= 4 ? digits[^4..] : null;
    }

    private sealed record DispatchBlockerReading(Core.Models.Dispatch.DispatchBlocker Blocker, DateTime? DueUtc);
}
