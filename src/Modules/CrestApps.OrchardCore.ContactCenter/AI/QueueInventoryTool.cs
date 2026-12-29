using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core.Models.Dispatch;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Reports.Models;
using CrestApps.OrchardCore.ContactCenter.Reports.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Lists what each campaign and queue holds: waiting, reserved, assigned, due now, held back and why, records in no queue
/// and records assigned to a user for manual work.
/// </summary>
internal sealed class QueueInventoryTool : ContactCenterAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "contactCenterQueueInventory";

    private const int MaxCampaigns = 20;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "campaignOrQueue": { "type": "string", "description": "Optional. Only this queue or campaign, by name or id, for example 'Lead Generation'." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Shows what each contact center campaign and queue holds right now: records waiting, reserved and assigned, how many can be dialed now, how many are held back and why, the oldest waiting record, records that are in no queue, and records assigned to a user for manual work. Campaigns with no queue are called out. Returns findings and a verdict per campaign. Answer only from the result.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, ToolClock times, CancellationToken cancellationToken)
    {
        var filterText = Read(arguments, "campaignOrQueue");
        var names = await ContactCenterLookups.ReadQueueNamesAsync(services, cancellationToken);
        var queueIds = filterText is null
            ? [.. await ContactCenterLookups.OverseenAsync(services, user, names.Keys, cancellationToken)]
            : await ContactCenterLookups.FindOverseenQueueIdsAsync(services, user, filterText, cancellationToken);

        if (queueIds.Count == 0)
        {
            return Error(ContactCenterLookups.DescribeNoQueue(filterText));
        }

        var agents = (await services.GetRequiredService<IAgentProfileManager>().GetAllAsync(cancellationToken) ?? []).ToArray();
        var campaignIds = queueIds
            .Select(ContactCenterConstants.CampaignQueue.GetCampaignId)
            .Where(id => id is not null)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var inventory = campaignIds.Length == 0
            ? new DialerQueueInventory()
            : await services.GetRequiredService<IDialerQueueInventoryService>().GetInventoryAsync(
                new DialerQueueInventoryRequest { CampaignIds = campaignIds },
                cancellationToken);
        var summaries = inventory.Campaigns.ToDictionary(summary => summary.CampaignId, StringComparer.Ordinal);
        var campaigns = new List<(string Name, string Verdict, object Result, bool Problem)>();

        foreach (var campaignId in campaignIds.Where(summaries.ContainsKey).OrderByDescending(id => summaries[id].PendingCount))
        {
            var queueId = ContactCenterConstants.CampaignQueue.CreateId(campaignId);
            var name = names.GetValueOrDefault(queueId) ?? campaignId;
            var (signedIn, available, busy) = ContactCenterLookups.CountAgents(agents, queueId);
            var rows = inventory.Rows.Where(row => string.Equals(row.CampaignId, campaignId, StringComparison.Ordinal)).ToArray();
            var analysis = CampaignInventoryAnalyzer.Analyze(new CampaignInventoryFacts(campaignId, name, summaries[campaignId], rows, signedIn, available, busy), times);
            var summary = summaries[campaignId];
            var automated = CampaignInventoryAnalyzer.CountAutomated(rows);
            var queued = rows.Where(row => row.QueueId is not null).ToArray();

            campaigns.Add((name, analysis.Verdict, new
            {
                id = campaignId,
                name,
                verdict = analysis.Verdict,
                pending = summary.PendingCount,
                dialableNow = summary.DialableNowCount,
                heldBack = Math.Max(0, summary.HeldBackCount - automated),
                workedByAI = automated > 0 ? automated : (int?)null,
                scheduledForLater = summary.ScheduledForLaterCount,
                summary.NextDueUtc,
                notInAnyQueue = Math.Max(0, summary.NotInAnyQueueCount - automated),
                assignedToUserForManualWork = summary.AssignedToUserCount,
                otherHeldBack = summary.OtherHeldBackCount,
                heldBackReasons = summary.OtherHeldBackReasons.Select(bucket => new { reason = BlockerWords.Describe(bucket.Blocker), bucket.Count, bucket.NextDueUtc }),
                notExplained = summary.NotEvaluatedCount,
                queue = new
                {
                    waiting = queued.Sum(row => row.WaitingCount),
                    reserved = queued.Sum(row => row.ReservedCount),
                    assigned = queued.Sum(row => row.AssignedCount),
                    oldestWaitingUtc = queued.Where(row => row.OldestWaitingUtc.HasValue).Select(row => row.OldestWaitingUtc).DefaultIfEmpty().Min(),
                    lastDialedUtc = queued.Select(row => row.LastDialedUtc).DefaultIfEmpty().Max(),
                    profiles = queued.Select(row => new { profile = row.StampedProfileName, mode = row.StampedProfileMode, enabled = row.StampedProfileEnabled, row.WaitingCount }),
                },
                signedInAgents = signedIn,
                availableAgents = available,
                busyAgents = busy,
                findings = analysis.Findings,
            }, analysis.Findings.Any(finding => finding.Likelihood is Likelihood.Certain or Likelihood.Likely)));
        }

        // A campaign with nothing pending is not in the inventory; it is listed by name so it is not mistaken for missing.
        var idle = campaignIds
            .Where(id => !summaries.ContainsKey(id))
            .Select(id => names.GetValueOrDefault(ContactCenterConstants.CampaignQueue.CreateId(id)) ?? id)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var storedQueueIds = queueIds.Where(id => !ContactCenterConstants.IsCampaignQueue(id)).ToArray();
        var queues = new List<(string Name, int Waiting, bool Unattended, object Result)>();

        if (storedQueueIds.Length > 0)
        {
            var queueItems = services.GetRequiredService<IQueueItemManager>();
            var waiting = await queueItems.CountWaitingByQueueIdsAsync(storedQueueIds, cancellationToken);
            var now = services.GetRequiredService<IClock>().UtcNow;

            foreach (var queueId in storedQueueIds)
            {
                var count = waiting.GetValueOrDefault(queueId);
                var oldest = count > 0 ? await queueItems.FindLongestWaitingAsync(queueId, cancellationToken) : null;
                var (signedIn, available, busy) = ContactCenterLookups.CountAgents(agents, queueId);

                var name = names.GetValueOrDefault(queueId) ?? queueId;
                var unattended = count > 0 && signedIn == 0;

                queues.Add((name, count, unattended, new
                {
                    id = queueId,
                    name,
                    waiting = count,
                    oldestWaitingUtc = oldest?.QueueEnteredUtc,
                    oldestWaitingMinutes = oldest is null ? (double?)null : Math.Round((now - oldest.QueueEnteredUtc).TotalMinutes, 1),
                    signedInAgents = signedIn,
                    availableAgents = available,
                    busyAgents = busy,
                    note = unattended ? "Work is waiting but no agent is signed in to this queue." : null,
                }));
            }
        }

        var parts = new List<string>();

        if (storedQueueIds.Length > 0)
        {
            parts.Add(DescribeQueues(queues.Select(queue => (queue.Name, queue.Waiting, queue.Unattended)).ToArray()));
        }

        if (campaignIds.Length > 0)
        {
            var problems = campaigns.Where(campaign => campaign.Problem).ToArray();

            parts.Add(campaigns.Count == 0
                ? campaignIds.Length == 1 ? $"Campaign '{idle[0]}' has no pending records." : "No campaign has pending records."
                : $"{campaigns.Count} campaign(s) have pending records; {problems.Length} of them have a problem." +
                    string.Concat((problems.Length > 0 ? problems : campaigns.Count == 1 ? [campaigns[0]] : []).Take(3).Select(campaign => $" {campaign.Verdict}")));
        }

        return new
        {
            nowUtc = inventory.GeneratedUtc == default ? services.GetRequiredService<IClock>().UtcNow : inventory.GeneratedUtc,
            times.TimeZone,
            verdict = string.Join(" ", parts),
            campaigns = Limit(campaigns.OrderByDescending(campaign => campaign.Problem).Select(campaign => campaign.Result), MaxCampaigns),
            campaignsWithNothingPending = Limit(idle),
            queues = Limit(queues.OrderByDescending(queue => queue.Unattended).ThenByDescending(queue => queue.Waiting).Select(queue => queue.Result)),
        };
    }

    // The queues with work nobody is signed in to come first: they are what the person has to act on.
    private static string DescribeQueues((string Name, int Waiting, bool Unattended)[] queues)
    {
        var withWork = queues
            .Where(queue => queue.Waiting > 0)
            .OrderByDescending(queue => queue.Unattended)
            .ThenByDescending(queue => queue.Waiting)
            .ToArray();

        if (withWork.Length == 0)
        {
            return queues.Length == 1 ? $"Nothing is waiting in queue '{queues[0].Name}'." : "Nothing is waiting in any queue.";
        }

        const int shown = 5;
        var more = withWork.Length > shown ? $", and {withWork.Length - shown} more" : string.Empty;

        return $"{withWork.Length} queue(s) have work waiting: " +
            string.Join(", ", withWork.Take(shown).Select(queue => $"'{queue.Name}' {queue.Waiting}{(queue.Unattended ? " with no agent signed in to it" : string.Empty)}")) +
            $"{more}.";
    }
}
