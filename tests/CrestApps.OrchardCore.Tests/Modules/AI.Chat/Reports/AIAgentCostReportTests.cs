using CrestApps.Core;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Services;
using CrestApps.OrchardCore.AI.Core.Models;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat.Reports;

/// <summary>
/// The costs of the AI agents: whose cost each request is, and which agent costs the most.
/// </summary>
public sealed class AIAgentCostReportTests
{
    private static readonly Dictionary<string, AIDeploymentPricing> _pricing = new(StringComparer.OrdinalIgnoreCase)
    {
        // One unit of currency for each 1,000 input tokens, so a cost reads as thousands of tokens.
        ["usd"] = Pricing("USD"),
        ["eur"] = Pricing("EUR"),
    };

    [Fact]
    public void AnAgentsRequests_AreItsOwnCost_NotTheCostOfTheProfileThatCalledIt()
    {
        // Arrange
        var records = new[]
        {
            Record("sales", "usd", 1_000, session: "session-1"),
            Record("sales", "usd", 6_000, session: "session-1", agent: "research"),
            Record("sales", "usd", 1_000, session: "session-2"),
        };

        // Act
        var rows = AIAgentCostReport.BuildRows(records, _pricing);

        // Assert
        Assert.Equal(["research", "sales"], rows.Select(row => row.ProfileId));
        Assert.Equal([6m, 2m], rows.Select(row => row.EstimatedCost));
        Assert.Equal([0.75, 0.25], rows.Select(row => row.CostShare));
        Assert.Equal([1, 2], rows.Select(row => row.RequestCount));
        Assert.Equal([1, 2], rows.Select(row => row.ConversationCount));
        Assert.Equal([6_000L, 2_000L], rows.Select(row => row.TotalTokens));
    }

    [Fact]
    public void AnAgentThatRunsOutsideAConversation_IsCounted()
    {
        // A workflow, a ticket or another system runs a profile without a chat session, so the record names no profile.
        var rows = AIAgentCostReport.BuildRows([Record(profile: null, "usd", 3_000, agent: "triage")], _pricing);

        // Assert
        var row = Assert.Single(rows);
        Assert.Equal("triage", row.ProfileId);
        Assert.Equal("Triage name", row.RecordedName);
        Assert.Equal(0, row.ConversationCount);
        Assert.Equal(3m, row.EstimatedCost);
    }

    [Fact]
    public void RequestsNoAgentMade_KeepTheTotalWhole_AndComeLast()
    {
        // Arrange
        var records = new[]
        {
            Record(profile: null, "usd", 9_000),
            Record("sales", "usd", 1_000),
        };

        // Act
        var rows = AIAgentCostReport.BuildRows(records, _pricing);

        // Assert
        Assert.Equal(["sales", null], rows.Select(row => row.ProfileId));
        Assert.Equal([0.1, 0.9], rows.Select(row => row.CostShare));
    }

    [Fact]
    public void AnAgentWithSomeRequestsWithoutAPrice_KeepsOneRow_AndSaysItsCostIsAMinimum()
    {
        // Arrange
        var records = new[]
        {
            Record("sales", "usd", 1_000),
            Record("sales", "unpriced", 5_000),
            Record("support", "usd", 2_000),
        };

        // Act
        var rows = AIAgentCostReport.BuildRows(records, _pricing);

        // Assert
        Assert.Equal(["support", "sales"], rows.Select(row => row.ProfileId));
        Assert.Equal([false, true], rows.Select(row => row.HasUnpricedRequests));
        Assert.Equal([2m, 1m], rows.Select(row => row.EstimatedCost));
        Assert.Equal(6_000L, rows[1].TotalTokens);
        Assert.Equal(2, rows[1].RequestCount);
    }

    [Fact]
    public void AnAgentWithoutAnyPrice_HasNoCost_AndComesAfterThoseThatHaveOne()
    {
        // Arrange
        var records = new[]
        {
            Record("local", "unpriced", 50_000),
            Record("sales", "usd", 1_000),
        };

        // Act
        var rows = AIAgentCostReport.BuildRows(records, _pricing);

        // Assert
        Assert.Equal(["sales", "local"], rows.Select(row => row.ProfileId));
        Assert.Null(rows[1].EstimatedCost);
        Assert.Null(rows[1].CostShare);
        Assert.Null(rows[1].Currency);
        Assert.False(rows[1].HasUnpricedRequests);
    }

    [Fact]
    public void WithoutPrices_TheAgentThatUsedTheMostTokensComesFirst()
    {
        var rows = AIAgentCostReport.BuildRows([Record("small", "unpriced", 10), Record("large", "unpriced", 20)], pricing: null);

        Assert.Equal(["large", "small"], rows.Select(row => row.ProfileId));
    }

    [Fact]
    public void CostsInDifferentCurrencies_AreNeverAddedOrCompared()
    {
        // Arrange
        var records = new[]
        {
            Record("sales", "usd", 1_000),
            Record("support", "usd", 3_000),
            Record("sales", "eur", 9_000),
            Record("sales", "unpriced", 10),
        };

        // Act
        var rows = AIAgentCostReport.BuildRows(records, _pricing);

        // Assert
        Assert.Equal(
            [("EUR", "sales", 9m, 1d), ("USD", "support", 3m, 0.75), ("USD", "sales", 1m, 0.25)],
            rows.Where(row => row.EstimatedCost.HasValue).Select(row => (row.Currency, row.ProfileId, row.EstimatedCost.Value, row.CostShare.Value)));

        // Which currency the unpriced request would have been in is not known, so it stays apart.
        var unpriced = Assert.Single(rows, row => row.EstimatedCost is null);
        Assert.Equal("sales", unpriced.ProfileId);
        Assert.Equal(1, unpriced.RequestCount);
    }

    private static AICompletionUsageRecord Record(string profile, string deployment, int inputTokens, string session = null, string agent = null)
    {
        var record = new AICompletionUsageRecord
        {
            ProfileId = profile,
            SessionId = session,
            DeploymentName = deployment,
            InputTokenCount = inputTokens,
            TotalTokenCount = inputTokens,
        };

        if (agent is not null)
        {
            record.Put(new AIAgentUsage { ProfileId = agent, Name = char.ToUpperInvariant(agent[0]) + agent[1..] + " name" });
        }

        return record;
    }

    private static AIDeploymentPricing Pricing(string currency)
        => new()
        {
            Currency = currency,
            Prices = [new AIDeploymentPrice { Meter = AIUsageMeters.InputTokens, Amount = 1m, Per = 1_000 }],
        };
}
