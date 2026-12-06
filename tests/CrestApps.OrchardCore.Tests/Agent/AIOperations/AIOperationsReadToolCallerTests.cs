using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Agent.Analytics;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Quality;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Tests.Agent.AIQuality;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.Agent.AIOperations;

/// <summary>
/// The tools of the AI Operations Agent that read conversations, contact memory, quality figures, tests, alerts, chat
/// analytics and profiles act for the person in the chat: being allowed to use the tool is not enough, the caller also
/// needs the permission the matching admin page or API asks for, so they read nothing an admin page would not show them.
/// </summary>
public sealed class AIOperationsReadToolCallerTests
{
    public static TheoryData<string, string> Tools => new()
    {
        { ListAIConversationsTool.TheName, "ManageAIProfiles" },
        { ViewAIConversationTool.TheName, "ManageAIProfiles" },
        { GetAIContactMemoryTool.TheName, "ManageAIProfiles" },
        { ListAIProfilesTool.TheName, "ManageAIProfiles" },
        { ViewAIProfileTool.TheName, "ManageAIProfiles" },
        { SummarizeAIQualityTool.TheName, "ManageAIQuality" },
        { ListAITestCasesTool.TheName, "ManageAIQuality" },
        { RunAITestsTool.TheName, "ManageAIQuality" },
        { ListAIAlertsTool.TheName, "ManageAIQuality" },
        { QueryChatSessionMetricsTool.TheName, "ViewChatAnalytics" },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RefusesWithoutAnyCheck(string toolName, string permission)
    {
        // Arrange
        _ = permission;

        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Empty(harness.Checks);
        Assert.Equal(0, harness.Writes);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerLacksThePermissionOfTheAdminPage_RefusesAndReadsNothing(string toolName, string permission)
    {
        // Arrange
        var harness = CreateHarness();
        harness.Authorize = (_, _) => false;

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Equal(permission, Assert.Single(harness.Checks));
        Assert.DoesNotContain("refund", result, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, harness.Writes);
    }

    [Fact]
    public async Task ViewAIConversation_WhenTheCallerHoldsThePermission_ReturnsTheTranscript()
    {
        // Arrange
        var harness = CreateHarness();
        harness.Authorize = (permission, _) => permission.Name == "ManageAIProfiles";

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ViewAIConversationTool(), services, new() { ["sessionId"] = "session-1" });

        // Assert
        Assert.Contains("I want a refund now.", result, StringComparison.Ordinal);
        Assert.Equal("ManageAIProfiles", harness.Checks[0]);
    }

    [Fact]
    public async Task ListAITestCases_WhenTheCallerHoldsThePermission_ListsTheTestCases()
    {
        // Arrange
        var harness = CreateHarness();
        harness.Authorize = (permission, _) => permission.Name == "ManageAIQuality";

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListAITestCasesTool(), services);

        // Assert
        Assert.Contains("Wants a refund.", result, StringComparison.Ordinal);
        Assert.Equal("ManageAIQuality", harness.Checks[0]);
    }

    private static AIQualityToolHarness CreateHarness()
    {
        var harness = new AIQualityToolHarness();

        harness.Profiles.Add(new AIProfile { ItemId = "support", Name = "support", DisplayText = "Support refund desk" });
        harness.TestCases.Add(new AITestCase { ItemId = "test-1", Name = "Refund", ProfileId = "support", Scenario = "Wants a refund." });
        harness.Rules.Add(new AIAlertRule { ItemId = "rule-1", Name = "Refund complaints" });
        harness.AddConversation("session-1", "support", "I want a refund now.");

        return harness;
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
        => toolName switch
        {
            ListAIConversationsTool.TheName => (new ListAIConversationsTool(), []),
            ViewAIConversationTool.TheName => (new ViewAIConversationTool(), new() { ["sessionId"] = "session-1" }),
            GetAIContactMemoryTool.TheName => (new GetAIContactMemoryTool(), new() { ["contactId"] = "contact-1" }),
            ListAIProfilesTool.TheName => (new ListAIProfilesTool(), []),
            ViewAIProfileTool.TheName => (new ViewAIProfileTool(), new() { ["profileId"] = "support" }),
            SummarizeAIQualityTool.TheName => (new SummarizeAIQualityTool(), []),
            ListAITestCasesTool.TheName => (new ListAITestCasesTool(), []),
            RunAITestsTool.TheName => (new RunAITestsTool(), new() { ["testCaseIds"] = new[] { "test-1" } }),
            ListAIAlertsTool.TheName => (new ListAIAlertsTool(), []),
            QueryChatSessionMetricsTool.TheName => (new QueryChatSessionMetricsTool(), []),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
}
