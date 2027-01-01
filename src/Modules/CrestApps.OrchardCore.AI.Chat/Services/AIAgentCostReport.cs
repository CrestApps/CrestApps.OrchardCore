using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.AI.Chat.Models;
using CrestApps.OrchardCore.AI.Core.Models;

namespace CrestApps.OrchardCore.AI.Chat.Services;

/// <summary>
/// The AI agents half of the AI usage report: which agent each request is the cost of, and what each agent cost.
/// </summary>
internal static class AIAgentCostReport
{
    /// <summary>
    /// The agents that used AI, the most expensive first, with the requests no agent made last. Costs in different
    /// currencies are never added: an agent has a row for each currency it cost something in.
    /// </summary>
    /// <param name="records">The records to count.</param>
    /// <param name="pricing">The prices of the deployments, by deployment name.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<AIAgentCostRow> BuildRows(
        IEnumerable<AICompletionUsageRecord> records,
        IReadOnlyDictionary<string, AIDeploymentPricing> pricing)
    {
        var rows = records
            .Select(record => (Record: record, Agent: GetAgent(record)))
            .GroupBy(entry => entry.Agent.ProfileId ?? string.Empty, entry => entry, StringComparer.Ordinal)
            .SelectMany(agent => BuildAgentRows(agent.Key, [.. agent], pricing))
            .ToList();

        var totals = AICompletionUsageReport
            .SumCosts(rows.Select(row => (row.Currency, row.EstimatedCost)))
            .ToDictionary(total => total.Currency, total => total.Cost, StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            if (row.EstimatedCost is { } cost && totals[row.Currency] > 0)
            {
                row.CostShare = (double)(cost / totals[row.Currency]);
            }
        }

        return rows
            .OrderBy(row => row.ProfileId is null)
            .ThenBy(row => row.EstimatedCost is null)
            .ThenBy(row => row.Currency, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(row => row.EstimatedCost)
            .ThenByDescending(row => row.TotalTokens)
            .ThenBy(row => row.ProfileId, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Whether a request is one of a profile's: made in its conversations, by it or by an agent it called, or made by the
    /// profile without a conversation, such as the analysis of a finished one.
    /// </summary>
    /// <param name="record">The record of the request.</param>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <returns><see langword="true"/> when the request is one of the profile's.</returns>
    public static bool BelongsTo(AICompletionUsageRecord record, string profileId)
        => string.Equals(
            string.IsNullOrEmpty(record.ProfileId) ? GetAgent(record).ProfileId : record.ProfileId,
            profileId,
            StringComparison.Ordinal);

    // The agent that was running, or else the profile of the conversation, which made the request itself.
    private static AIAgentUsage GetAgent(AICompletionUsageRecord record)
        => record.TryGet<AIAgentUsage>(out var agent) && !string.IsNullOrEmpty(agent.ProfileId)
            ? agent
            : new AIAgentUsage { ProfileId = record.ProfileId };

    private static IEnumerable<AIAgentCostRow> BuildAgentRows(
        string profileId,
        IReadOnlyList<(AICompletionUsageRecord Record, AIAgentUsage Agent)> entries,
        IReadOnlyDictionary<string, AIDeploymentPricing> pricing)
    {
        var currencies = entries
            .Select(entry => GetCurrency(entry.Record, pricing))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Requests without a price stay on the agent's row, unless it has several and which one is theirs is not known.
        var unpricedCurrency = currencies.Count == 1 ? currencies[0] : null;

        foreach (var group in entries.GroupBy(entry => GetCurrency(entry.Record, pricing) ?? unpricedCurrency, StringComparer.OrdinalIgnoreCase))
        {
            var records = group.Select(entry => entry.Record).ToList();

            yield return new AIAgentCostRow
            {
                ProfileId = string.IsNullOrEmpty(profileId) ? null : profileId,
                RecordedName = group.Select(entry => entry.Agent.Name).FirstOrDefault(name => !string.IsNullOrEmpty(name)),
                RequestCount = records.Count,
                ConversationCount = records
                    .Select(record => string.IsNullOrEmpty(record.SessionId) ? record.InteractionId : record.SessionId)
                    .Where(id => !string.IsNullOrEmpty(id))
                    .Distinct(StringComparer.Ordinal)
                    .Count(),
                TotalTokens = records.Sum(record => (long)record.TotalTokenCount),
                Currency = group.Key,
                EstimatedCost = group.Key is null ? null : AIUsageCostEstimator.Estimate(records, pricing),
                HasUnpricedRequests = group.Key is not null && records.Any(record => GetCurrency(record, pricing) is null),
            };
        }
    }

    private static string GetCurrency(AICompletionUsageRecord record, IReadOnlyDictionary<string, AIDeploymentPricing> pricing)
        => AIUsageCostEstimator.GetPricing(pricing, record)?.Currency is { Length: > 0 } currency ? currency : null;
}
