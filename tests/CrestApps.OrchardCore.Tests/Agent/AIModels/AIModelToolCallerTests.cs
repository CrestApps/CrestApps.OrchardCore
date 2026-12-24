using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Agent.AIModels;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.Agent.AIModels;

/// <summary>
/// Every provider connection, deployment and voice tool runs for whoever may chat with the profile that includes it:
/// a caller who is not signed in and a caller who holds no permission get the same answer, and no permission is
/// checked.
/// </summary>
public sealed class AIModelToolCallerTests
{
    public static TheoryData<string> Tools => new()
    {
        ListAIProviderConnectionsTool.TheName,
        ListAIDeploymentsTool.TheName,
        SaveAIDeploymentTool.TheName,
        SetAIDeploymentPricingTool.TheName,
        DeleteAIDeploymentTool.TheName,
        ListAIVoicesTool.TheName,
        DeleteAIVoiceTool.TheName,
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutAnyCheck(string toolName)
    {
        // Arrange
        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(harness.Checks);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutAnyCheck(string toolName)
    {
        // Arrange
        var harness = CreateHarness();
        harness.Authorize = (_, _) => false;

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(harness.Checks);
    }

    [Fact]
    public async Task ListAIProviderConnections_WhenNobodyIsSignedIn_ListsTheConnections()
    {
        // Arrange
        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListAIProviderConnectionsTool(), services);

        // Assert
        Assert.Contains("connection-1", result, StringComparison.Ordinal);
    }

    private static AIModelToolHarness CreateHarness()
    {
        var harness = new AIModelToolHarness();

        harness.AddConnection("connection-1", AIModelToolHarness.OpenAI, "openai");
        harness.AddDeployment("deployment-1", AIModelToolHarness.OpenAI, "gpt-4o", "openai");
        harness.AddDeployment("speech-1", AIModelToolHarness.ElevenLabs, "voices", configure: deployment => deployment.Put(new AIDeploymentMetadata { Features = ["textToSpeech"] }));
        harness.Media.AddFile("voices/ceo.mp3", [1, 2, 3]);

        return harness;
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
        => toolName switch
        {
            ListAIProviderConnectionsTool.TheName => (new ListAIProviderConnectionsTool(), []),
            ListAIDeploymentsTool.TheName => (new ListAIDeploymentsTool(), []),
            SaveAIDeploymentTool.TheName => (new SaveAIDeploymentTool(), new() { ["deploymentId"] = "deployment-1", ["model"] = "gpt-4.1" }),
            SetAIDeploymentPricingTool.TheName => (new SetAIDeploymentPricingTool(), new() { ["deploymentId"] = "deployment-1", ["prices"] = Array.Empty<object>() }),
            DeleteAIDeploymentTool.TheName => (new DeleteAIDeploymentTool(), new() { ["deploymentIds"] = new[] { "deployment-1" } }),
            ListAIVoicesTool.TheName => (new ListAIVoicesTool(), new() { ["deploymentName"] = "voices" }),
            DeleteAIVoiceTool.TheName => (new DeleteAIVoiceTool(), new() { ["deploymentName"] = "voices", ["voiceId"] = "voice-calm" }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
}
