using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Prompts and resources the MCP server exposes get a "Who may use it" card (their own permission by default) whose
/// rule recipes and deployments carry.
/// </summary>
public sealed class McpCapabilityAccessDisplayDriverTests
{
    [Fact]
    public async Task PromptEdit_ShowsThePromptsOwnPermission_AndNoKind()
    {
        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<AIToolAccessRuleViewModel>(
            CreatePromptDriver().Edit(new McpPrompt { ItemId = "p1", Name = "summarize" }, null)));

        // Assert
        Assert.Equal("AccessMcpPrompt_p1", model.DefaultPermissionName);
        Assert.False(model.ShowKind);
        Assert.True(model.AllowsAnyone);
    }

    [Fact]
    public async Task PromptUpdate_Anyone_IsSaved()
    {
        // Arrange
        var prompt = new McpPrompt { ItemId = "p1", Name = "summarize" };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone });

        // Act
        await CreatePromptDriver().UpdateAsync(prompt, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.True(prompt.TryGet<McpCapabilityAccessMetadata>(out var access));
        Assert.Equal(AIToolCallers.Anyone, access.Callers);
    }

    [Fact]
    public async Task ResourceUpdate_AnUnknownPermission_IsRefused()
    {
        // Arrange
        var resource = new McpResource { ItemId = "r1", DisplayText = "Docs" };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = ["NoSuchPermission"] });

        // Act
        await new McpResourceAccessDisplayDriver(AIToolAccessRuleEditorTestFactory.Create("*"), new PassThroughStringLocalizer<McpResourceAccessDisplayDriver>())
            .UpdateAsync(resource, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.False(resource.TryGet<McpCapabilityAccessMetadata>(out _));
    }

    [Fact]
    public void PopulateAccess_TakesTheRuleFromRecipeData_AndLeavesOtherProperties()
    {
        // Arrange
        var resource = new McpResource { ItemId = "r1" };
        resource.Properties["FtpConnectionMetadata"] = "kept";
        var data = JsonNode.Parse("""
            {
              "Properties": {
                "McpCapabilityAccessMetadata": { "Callers": "SignedInUsers" },
                "FtpConnectionMetadata": { "Host": "ignored" }
              }
            }
            """);

        // Act
        McpPromptHandler.PopulateAccess(resource, data);

        // Assert
        Assert.True(resource.TryGet<McpCapabilityAccessMetadata>(out var access));
        Assert.Equal(AIToolCallers.SignedInUsers, access.Callers);
        Assert.Equal("kept", resource.Properties["FtpConnectionMetadata"]);
    }

    private static McpPromptAccessDisplayDriver CreatePromptDriver()
        => new(AIToolAccessRuleEditorTestFactory.Create("*"), new PassThroughStringLocalizer<McpPromptAccessDisplayDriver>());
}
