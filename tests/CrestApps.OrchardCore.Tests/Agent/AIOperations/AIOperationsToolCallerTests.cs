using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Agent.ApiKeys;
using CrestApps.OrchardCore.AI.Agent.ChatSessions;
using CrestApps.OrchardCore.AI.Agent.Connections;
using CrestApps.OrchardCore.AI.Agent.McpServer;
using CrestApps.OrchardCore.AI.Agent.Memory;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Protocol;

namespace CrestApps.OrchardCore.Tests.Agent.AIOperations;

/// <summary>
/// The API key, conversation, memory, MCP and A2A tools check no permission: whoever can chat with the profile may run
/// them, a visitor who is not signed in and a signed-in caller who holds no permission alike. Only the tools that work
/// on the caller's own data need a signed-in caller, and they say so without speaking of permissions.
/// </summary>
public sealed class AIOperationsToolCallerTests
{
    public static TheoryData<string> Tools => new()
    {
        ListAIApiKeysTool.TheName,
        SaveAIApiKeyTool.TheName,
        DeleteAIApiKeyTool.TheName,
        DeleteAIConversationTool.TheName,
        ListMcpConnectionsTool.TheName,
        SaveMcpConnectionTool.TheName,
        DeleteMcpConnectionTool.TheName,
        ListMcpPromptsTool.TheName,
        SaveMcpPromptTool.TheName,
        DeleteMcpPromptTool.TheName,
        ListMcpResourcesTool.TheName,
        SaveMcpResourceTool.TheName,
        DeleteMcpResourceTool.TheName,
        ListA2AConnectionsTool.TheName,
        SaveA2AConnectionTool.TheName,
        DeleteA2AConnectionTool.TheName,
        ClearAIUserMemoryTool.TheName,
    };

    public static TheoryData<string> AnonymousTools => new()
    {
        ListAIApiKeysTool.TheName,
        SaveAIApiKeyTool.TheName,
        DeleteAIApiKeyTool.TheName,
        ListMcpConnectionsTool.TheName,
        SaveMcpConnectionTool.TheName,
        DeleteMcpConnectionTool.TheName,
        ListMcpPromptsTool.TheName,
        SaveMcpPromptTool.TheName,
        DeleteMcpPromptTool.TheName,
        ListMcpResourcesTool.TheName,
        SaveMcpResourceTool.TheName,
        DeleteMcpResourceTool.TheName,
        ListA2AConnectionsTool.TheName,
        SaveA2AConnectionTool.TheName,
        DeleteA2AConnectionTool.TheName,
    };

    [Theory]
    [MemberData(nameof(AnonymousTools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(harness.Checks);
    }

    [Theory]
    [InlineData(DeleteAIConversationTool.TheName)]
    [InlineData(ClearAIUserMemoryTool.TheName)]
    public async Task InvokeAsync_WhenTheToolWorksOnTheCallersOwnDataAndNobodyIsSignedIn_SaysSoAndChangesNothing(string toolName)
    {
        // Arrange
        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Contains("nobody is signed in", result, StringComparison.Ordinal);
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        AssertNothingChanged(harness);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = CreateHarness();
        harness.Authorize = (_, _) => false;

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(harness.Checks);
    }

    [Fact]
    public async Task DeleteMcpConnection_WhenNobodyIsSignedIn_DeletesTheConnection()
    {
        // Arrange
        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();
        var (tool, arguments) = Create(DeleteMcpConnectionTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.NotEmpty(harness.Deleted);
    }

    private static AIOperationsToolHarness CreateHarness()
    {
        var harness = new AIOperationsToolHarness();

        harness.AddProfile("profile-1", "support");
        harness.AddApiKey("key-1", AIApiKeyKind.Server);
        harness.Sessions.Add(new AIChatSession { SessionId = "session-1", ProfileId = "profile-1", UserId = AgentToolTestContext.UserId });
        harness.Interactions.Add(new ChatInteraction { ItemId = "interaction-1", OwnerId = AgentToolTestContext.UserId, Title = "Draft" });
        harness.Memories.Add(new AIMemoryEntry { ItemId = "memory-1", UserId = AgentToolTestContext.UserId, Name = "likes" });
        harness.AddSseConnection("mcp-1", "GitHub");
        harness.Prompts.Add(new McpPrompt { ItemId = "prompt-1", Name = "summarize", Prompt = new Prompt { Name = "summarize", Title = "Summarize" } });
        harness.Resources.Add(new McpResource { ItemId = "resource-1", Source = "file", DisplayText = "Docs", Resource = new Resource { Uri = "file://resource-1", Name = "docs" } });
        harness.AddA2AConnection("a2a-1", "Partner");

        return harness;
    }

    private static void AssertNothingChanged(AIOperationsToolHarness harness)
    {
        Assert.Empty(harness.UpdatedApiKeys);
        Assert.Empty(harness.DeletedSessions);
        Assert.Empty(harness.DeletedAllProfiles);
        Assert.Empty(harness.Saved);
        Assert.Empty(harness.Deleted);
        Assert.Single(harness.ApiKeys);
        Assert.Single(harness.Memories);
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
        => toolName switch
        {
            ListAIApiKeysTool.TheName => (new ListAIApiKeysTool(), []),
            SaveAIApiKeyTool.TheName => (new SaveAIApiKeyTool(), new() { ["apiKeyId"] = "key-1", ["enabled"] = false }),
            DeleteAIApiKeyTool.TheName => (new DeleteAIApiKeyTool(), new() { ["apiKeyIds"] = new[] { "key-1" } }),
            DeleteAIConversationTool.TheName => (new DeleteAIConversationTool(), new() { ["sessionId"] = "session-1" }),
            ListMcpConnectionsTool.TheName => (new ListMcpConnectionsTool(), []),
            SaveMcpConnectionTool.TheName => (new SaveMcpConnectionTool(), new() { ["connectionId"] = "mcp-1", ["title"] = "Changed" }),
            DeleteMcpConnectionTool.TheName => (new DeleteMcpConnectionTool(), new() { ["connectionIds"] = new[] { "mcp-1" } }),
            ListMcpPromptsTool.TheName => (new ListMcpPromptsTool(), []),
            SaveMcpPromptTool.TheName => (new SaveMcpPromptTool(), new() { ["promptId"] = "prompt-1", ["title"] = "Changed" }),
            DeleteMcpPromptTool.TheName => (new DeleteMcpPromptTool(), new() { ["promptIds"] = new[] { "prompt-1" } }),
            ListMcpResourcesTool.TheName => (new ListMcpResourcesTool(), []),
            SaveMcpResourceTool.TheName => (new SaveMcpResourceTool(), new() { ["resourceId"] = "resource-1", ["title"] = "Changed" }),
            DeleteMcpResourceTool.TheName => (new DeleteMcpResourceTool(), new() { ["resourceIds"] = new[] { "resource-1" } }),
            ListA2AConnectionsTool.TheName => (new ListA2AConnectionsTool(), []),
            SaveA2AConnectionTool.TheName => (new SaveA2AConnectionTool(), new() { ["connectionId"] = "a2a-1", ["title"] = "Changed" }),
            DeleteA2AConnectionTool.TheName => (new DeleteA2AConnectionTool(), new() { ["connectionIds"] = new[] { "a2a-1" } }),
            ClearAIUserMemoryTool.TheName => (new ClearAIUserMemoryTool(), []),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
}
