using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Queries the dialer decision log: the routing decisions and dial suppressions, by agent, campaign, queue, activity,
/// reason and time, summed up by reason, with a drained queue called out.
/// </summary>
internal sealed class DecisionLogTool : ContactCenterAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "contactCenterDecisionLog";

    private const int DefaultHours = 24;
    private const int MaxHours = 168;
    private const int MaxRecent = 25;

    private static readonly string[] _instantFormats =
    [
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mmzzz",
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm'Z'",
    ];

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "agent": { "type": "string", "description": "Optional. Only decisions about this agent: user name, display name or id." },
            "campaign": { "type": "string", "description": "Optional. Only this campaign, by name or id." },
            "queue": { "type": "string", "description": "Optional. Only this stored queue, by name or id." },
            "activityId": { "type": "string", "description": "Optional. Only decisions about this activity (record) id." },
            "reason": { "type": "string", "description": "Optional. Only this reason, for example NoDestination, RetryCoolDown, OutsideCallingWindow, NoAgentsAvailable." },
            "kind": { "type": "string", "enum": ["routing", "suppression"], "description": "Optional. Only routing decisions or only dial suppressions." },
            "from": { "type": "string", "description": "Optional. Start of the period in the user's time zone: a date (2026-11-17) or a date and time (2026-11-17T09:00). Default 24 hours before the end. At most 7 days are read, so ask about an older day with both from and to. Leave it out when you don't know today's date; the result says what time it is now." },
            "to": { "type": "string", "description": "Optional. End of the period, in the same form. A date includes the whole day. Default now." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Queries the contact center dialer decision log: routing decisions and dial suppressions, filtered by agent, campaign, queue, activity, reason and date range of at most 7 days. Returns a summary by reason, recent decisions, and a clear call-out when many records were suppressed in seconds (for example NoDestination draining a queue). Answer only from the result.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, ToolClock times, CancellationToken cancellationToken)
    {
        var now = services.GetRequiredService<IClock>().UtcNow;
        var localClock = services.GetRequiredService<ILocalClock>();
        var (from, fromError) = await ReadBoundAsync(localClock, arguments, "from", upper: false);
        var (to, toError) = await ReadBoundAsync(localClock, arguments, "to", upper: true);

        if (fromError is not null || toError is not null)
        {
            return Error(fromError ?? toError);
        }

        var toUtc = to ?? now;
        var fromUtc = from ?? toUtc.AddHours(-DefaultHours);

        if (fromUtc >= toUtc)
        {
            return Error("The start of the period must be before its end.");
        }

        string periodNote = null;

        if (toUtc - fromUtc > TimeSpan.FromHours(MaxHours))
        {
            var askedFromUtc = fromUtc;

            fromUtc = toUtc.AddHours(-MaxHours);
            periodNote = $"Only the last {MaxHours / 24} days of the period were read, from {times.Format(fromUtc)} to {times.Format(toUtc)}. Nothing from {times.Format(askedFromUtc)} until then was looked at: ask again with an earlier end for it.";
        }

        var query = new DialerDecisionLogQuery
        {
            FromUtc = fromUtc,
            ToUtc = toUtc,
            ActivityItemId = Read(arguments, "activityId"),
            Reason = DecisionPatterns.StoredReason(Read(arguments, "reason")),
            EventType = Read(arguments, "kind")?.ToLowerInvariant() switch
            {
                "routing" => ContactCenterConstants.Events.RoutingDecisionMade,
                "suppression" => ContactCenterConstants.Events.DialSuppressed,
                _ => null,
            },
        };

        var names = await ContactCenterLookups.ReadQueueNamesAsync(services, cancellationToken);

        if (Read(arguments, "agent") is { } agentText)
        {
            var (agent, candidates) = ContactCenterLookups.FindAgent(await ContactCenterLookups.GetVisibleAgentsAsync(services, user, cancellationToken), agentText);

            if (agent is null)
            {
                return candidates.Count == 0
                    ? Error($"You don't oversee any agent that matches '{agentText}'.")
                    : Error(ContactCenterLookups.DescribeCandidates(agentText, candidates));
            }

            query.AgentId = agent.ItemId;
        }

        if (Read(arguments, "campaign") is { } campaignText)
        {
            var campaigns = (await ContactCenterLookups.FindOverseenQueueIdsAsync(services, user, campaignText, cancellationToken))
                .Where(ContactCenterConstants.IsCampaignQueue)
                .ToArray();

            if (campaigns.Length != 1)
            {
                return campaigns.Length == 0
                    ? Error($"You don't oversee any campaign that matches '{campaignText}'.")
                    : Error($"More than one campaign matches '{campaignText}': {string.Join(", ", campaigns.Select(id => names.GetValueOrDefault(id) ?? id))}.");
            }

            query.CampaignId = ContactCenterConstants.CampaignQueue.GetCampaignId(campaigns[0]);
        }

        if (Read(arguments, "queue") is { } queueText)
        {
            var queues = (await ContactCenterLookups.FindOverseenQueueIdsAsync(services, user, queueText, cancellationToken))
                .Where(id => !ContactCenterConstants.IsCampaignQueue(id))
                .ToArray();

            if (queues.Length != 1)
            {
                return queues.Length == 0
                    ? Error($"You don't oversee any queue that matches '{queueText}'.")
                    : Error($"More than one queue matches '{queueText}': {string.Join(", ", queues.Select(id => names.GetValueOrDefault(id) ?? id))}.");
            }

            query.QueueId = queues[0];
        }

        var all = await services.GetRequiredService<IDialerDecisionLog>().GetEntriesAsync(query, cancellationToken) ?? [];

        // Only the queues and campaigns the person oversees are shown, as on the live dashboard.
        var queueIds = all
            .Select(ScopeOf)
            .Where(id => id is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        // Work in no queue or campaign is placed by the queues its agent is signed in to, and shown to nobody without one.
        var agentIds = all
            .Where(entry => ScopeOf(entry) is null && !string.IsNullOrEmpty(entry.AgentId))
            .Select(entry => entry.AgentId)
            .ToHashSet(StringComparer.Ordinal);
        var agentsById = (agentIds.Count == 0 ? [] : await services.GetRequiredService<IAgentProfileManager>().GetAllAsync(cancellationToken) ?? [])
            .Where(agent => agent?.ItemId is not null && agentIds.Contains(agent.ItemId))
            .ToLookup(agent => agent.ItemId, StringComparer.Ordinal);

        IReadOnlyList<string> OversightQueuesOf(Core.Indexes.DialerDecisionIndex entry)
            => ContactCenterLookups.GetOversightQueueIds([ScopeOf(entry)], agentsById[entry.AgentId ?? string.Empty]);

        var overseen = await ContactCenterLookups.OverseenAsync(
            services,
            user,
            queueIds.Concat(agentsById.SelectMany(group => ContactCenterLookups.GetOversightQueueIds([], group))),
            cancellationToken);
        var inScope = all
            .Where(entry => OversightQueuesOf(entry).Any(overseen.Contains))
            .ToArray();
        var visible = inScope
            .OrderByDescending(entry => entry.LastSeenUtc)
            .Take(DecisionPatterns.MaxEntries)
            .ToArray();

        var analysis = DecisionLogAnalyzer.Analyze(visible, names, times);

        return new
        {
            nowUtc = now,
            times.TimeZone,
            period = new { fromUtc, toUtc },
            periodNote,
            verdict = periodNote is null ? analysis.Verdict : $"{periodNote} {analysis.Verdict}",
            matchingDecisions = analysis.Reasons.Sum(row => row.Decisions),

            // The same sentence whatever was left out: how much there is elsewhere is not for this person either.
            scope = "Decisions of queues and campaigns you don't oversee are not included, nor those about work in no queue whose agent is not signed in to a queue you oversee.",
            findings = analysis.Findings,
            byReason = Limit(analysis.Reasons.Select(row => new { row.Kind, row.Reason, row.Meaning, row.Decisions, row.Events, row.LastSeenUtc })),
            byCampaignOrQueue = Limit(visible
                .GroupBy(entry => ScopeOf(entry) ?? string.Empty)
                .Select(group => new { id = group.Key, name = names.GetValueOrDefault(group.Key), decisions = group.Sum(entry => Math.Max(1, entry.OccurrenceCount)) })
                .OrderByDescending(group => group.decisions)),
            recent = Limit(
                visible.Take(MaxRecent).Select(entry => new
                {
                    kind = entry.EventType == ContactCenterConstants.Events.DialSuppressed ? "Suppression" : "Routing",
                    reason = DecisionPatterns.NameOf(entry.Reason),
                    activityId = entry.ActivityItemId,
                    campaignId = entry.CampaignId,
                    queueId = entry.QueueId,
                    agentId = entry.AgentId,
                    times = Math.Max(1, entry.OccurrenceCount),
                    firstUtc = entry.OccurredUtc,
                    lastUtc = entry.LastSeenUtc,
                }),
                MaxRecent),
            readLimit = inScope.Length > DecisionPatterns.MaxEntries ? $"Only the newest {DecisionPatterns.MaxEntries} entries were read; narrow the period or filters for the rest." : null,
        };
    }

    // A time copied from another answer carries its offset, so it is an instant already. Any other is in the user's zone.
    private static async Task<(DateTime? Utc, string Error)> ReadBoundAsync(ILocalClock localClock, AIFunctionArguments arguments, string name, bool upper)
    {
        var text = Read(arguments, name);

        return DateTimeOffset.TryParseExact(text, _instantFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
            ? (instant.UtcDateTime, null)
            : await ListCallRecordingsTool.ReadBoundAsync(localClock, text, name, upper);
    }

    private static string ScopeOf(Core.Indexes.DialerDecisionIndex entry)
        => !string.IsNullOrEmpty(entry.CampaignId)
            ? ContactCenterConstants.CampaignQueue.CreateId(entry.CampaignId)
            : string.IsNullOrEmpty(entry.QueueId) ? null : entry.QueueId;
}
