using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Personas;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.ProfileTemplates;
using CrestApps.OrchardCore.AI.Agent.ToolInstances;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.Agent.AIConfiguration;

/// <summary>
/// Every AI profile, template, persona and tool instance tool runs for whoever reaches it: a caller who is not signed
/// in, or a signed-in caller who holds no permission, gets the work done, and no permission of the caller is checked.
/// </summary>
public sealed class AIConfigurationToolCallerTests
{
    public static TheoryData<string> Tools => new()
    {
        ListAIToolsTool.TheName,
        SaveAIProfileTool.TheName,
        SetAIProfileCapabilitiesTool.TheName,
        DeleteAIProfileTool.TheName,
        DiagnoseAIProfileTool.TheName,
        ListAIProfileVersionsTool.TheName,
        RestoreAIProfileVersionTool.TheName,
        TestAIProfileTool.TheName,
        ListAIProfileTemplatesTool.TheName,
        SaveAIProfileTemplateTool.TheName,
        DeleteAIProfileTemplateTool.TheName,
        ListAIPersonasTool.TheName,
        SaveAIPersonaTool.TheName,
        DeleteAIPersonaTool.TheName,
        ListAIToolInstancesTool.TheName,
        SaveAIToolInstanceTool.TheName,
        DeleteAIToolInstanceTool.TheName,
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutCheckingAPermission(string toolName)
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
        Assert.DoesNotContain(harness.Checks, check => !check.Visitor);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutCheckingAPermission(string toolName)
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
        Assert.DoesNotContain(harness.Checks, check => !check.Visitor);
    }

    [Fact]
    public async Task SaveAIProfile_WhenNobodyIsSignedIn_SavesTheChange()
    {
        // Arrange
        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();
        var (tool, arguments) = Create(SaveAIProfileTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Equal("Changed", Assert.Single(harness.Profiles.Updated).DisplayText);
    }

    [Fact]
    public async Task DeleteAIPersona_WhenTheCallerHoldsNoPermission_DeletesThePersona()
    {
        // Arrange
        var harness = CreateHarness();
        harness.Authorize = (_, _) => false;

        using var services = harness.Build();
        var (tool, arguments) = Create(DeleteAIPersonaTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Empty(harness.Personas);
    }

    [Fact]
    public async Task TestAIProfile_WhenNobodyIsSignedIn_SendsTheMessage()
    {
        // Arrange
        var harness = CreateHarness();
        harness.SignedIn = false;

        using var services = harness.Build();
        var (tool, arguments) = Create(TestAIProfileTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Single(harness.Completions);
        Assert.Empty(harness.Checks);
    }

    private static AIConfigurationToolHarness CreateHarness()
    {
        var harness = new AIConfigurationToolHarness();

        harness.AddProfile("support", "support");
        harness.Templates.Add(new AIProfileTemplate { ItemId = "template-1", Name = "template-1", Source = "SystemPrompt", DisplayText = "Template" });
        harness.Personas.Add(new AIPersona { ItemId = "persona-1", Name = "maya", Instructions = "Be warm." });
        harness.Instances.Add(new AIToolInstance { ItemId = "instance-1", Name = "orders", Source = "sitemap-documentation", Description = "Orders" });
        harness.Versions.Add(new AIProfileVersion { ItemId = "version-1", ProfileId = "support", Version = 1, Snapshot = new AIProfile { ItemId = "support", Name = "support" } });

        return harness;
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
        => toolName switch
        {
            ListAIToolsTool.TheName => (new ListAIToolsTool(), []),
            SaveAIProfileTool.TheName => (new SaveAIProfileTool(), new() { ["profileId"] = "support", ["title"] = "Changed" }),
            SetAIProfileCapabilitiesTool.TheName => (new SetAIProfileCapabilitiesTool(), new() { ["profileId"] = "support", ["toolNames"] = new[] { AIConfigurationToolHarness.SafeToolName } }),
            DeleteAIProfileTool.TheName => (new DeleteAIProfileTool(), new() { ["profileId"] = "support" }),
            DiagnoseAIProfileTool.TheName => (new DiagnoseAIProfileTool(), new() { ["profileId"] = "support" }),
            ListAIProfileVersionsTool.TheName => (new ListAIProfileVersionsTool(), new() { ["profileId"] = "support" }),
            RestoreAIProfileVersionTool.TheName => (new RestoreAIProfileVersionTool(), new() { ["profileId"] = "support", ["versionId"] = "version-1" }),
            TestAIProfileTool.TheName => (new TestAIProfileTool(), new() { ["profileId"] = "support", ["message"] = "Hi" }),
            ListAIProfileTemplatesTool.TheName => (new ListAIProfileTemplatesTool(), []),
            SaveAIProfileTemplateTool.TheName => (new SaveAIProfileTemplateTool(), new() { ["templateId"] = "template-1", ["title"] = "Changed" }),
            DeleteAIProfileTemplateTool.TheName => (new DeleteAIProfileTemplateTool(), new() { ["templateIds"] = new[] { "template-1" } }),
            ListAIPersonasTool.TheName => (new ListAIPersonasTool(), []),
            SaveAIPersonaTool.TheName => (new SaveAIPersonaTool(), new() { ["personaId"] = "persona-1", ["title"] = "Changed" }),
            DeleteAIPersonaTool.TheName => (new DeleteAIPersonaTool(), new() { ["personaIds"] = new[] { "persona-1" } }),
            ListAIToolInstancesTool.TheName => (new ListAIToolInstancesTool(), []),
            SaveAIToolInstanceTool.TheName => (new SaveAIToolInstanceTool(), new() { ["instanceId"] = "instance-1", ["description"] = "Changed" }),
            DeleteAIToolInstanceTool.TheName => (new DeleteAIToolInstanceTool(), new() { ["instanceIds"] = new[] { "instance-1" } }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
}
