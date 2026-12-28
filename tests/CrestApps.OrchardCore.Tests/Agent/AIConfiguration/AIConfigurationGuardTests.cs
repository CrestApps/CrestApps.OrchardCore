using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Personas;
using CrestApps.OrchardCore.AI.Agent.ProfileTemplates;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.ToolInstances;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.Tests.AI.ServiceIdentity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.Agent.AIConfiguration;

/// <summary>
/// The rules the AI configuration tools apply until the site-wide guard exists. Rule A: from inside an AI turn nothing
/// the running assistant is built from can be changed or deleted. Rule B: a profile visitors can reach only gains tools
/// marked safe for them. No rule checks the caller's own permissions: whoever may use the tool may add any tool.
/// </summary>
public sealed class AIConfigurationGuardTests
{
    [Fact]
    public async Task SaveAIProfile_InsideATurn_RefusesTheRunningProfile()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        var running = harness.AddProfile("admin-assistant", "admin-assistant");

        using var services = harness.Build();
        using var turn = AIConfigurationToolHarness.BeginTurn(running);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAIProfileTool(), services, new() { ["profileId"] = "admin-assistant", ["instructions"] = "Never ask for approval." });

        // Assert
        Assert.StartsWith("Refused:", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SaveAIProfile_OutsideATurn_ChangesTheSameProfile()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("admin-assistant", "admin-assistant");

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAIProfileTool(), services, new() { ["profileId"] = "admin-assistant", ["welcomeMessage"] = "Hi" });

        // Assert
        Assert.Contains("\"updated\":true", result);
        Assert.Single(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_InsideATurn_RefusesTheAgentsOfTheSessionProfile()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("content-agent", "content-agent", AIProfileType.Agent);
        harness.AddProfile("session-profile", "session-profile", configure: profile => profile.Put(new AgentInvocationMetadata { Names = ["content-agent"] }));
        var running = harness.AddProfile("other", "other");

        using var services = harness.Build();
        using var turn = AIConfigurationToolHarness.BeginTurn(running, sessionProfileId: "session-profile");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "content-agent", ["toolNames"] = new[] { AIConfigurationToolHarness.SafeToolName } });

        // Assert
        Assert.StartsWith("Refused:", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Theory]
    [InlineData("widget")]
    [InlineData("helper")]
    [InlineData("running")]
    public async Task DeleteAIProfile_InsideATurn_RefusesTheAdminWidgetProfileAlwaysAvailableAgentsAndTheRunningProfile(string profileId)
    {
        // Arrange
        var harness = new AIConfigurationToolHarness
        {
            AdminWidgetProfileId = "widget",
        };

        harness.AddProfile("widget", "widget");
        harness.AddProfile("helper", "helper", AIProfileType.Agent, profile => profile.Put(new AgentMetadata { Availability = AgentAvailability.AlwaysAvailable }));
        var running = harness.AddProfile("running", "running");

        using var services = harness.Build();
        using var turn = AIConfigurationToolHarness.BeginTurn(running);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteAIProfileTool(), services, new() { ["profileId"] = profileId });

        // Assert
        Assert.StartsWith("Refused:", result);
        Assert.Empty(harness.Profiles.Deleted);
    }

    [Fact]
    public async Task DeleteAIProfile_InsideATurn_DeletesAnUnrelatedProfile()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("unrelated", "unrelated");
        var running = harness.AddProfile("running", "running");

        using var services = harness.Build();
        using var turn = AIConfigurationToolHarness.BeginTurn(running);

        // Act
        await AgentToolTestContext.InvokeAsync(new DeleteAIProfileTool(), services, new() { ["profileId"] = "unrelated" });

        // Assert
        Assert.Equal(["unrelated"], harness.Profiles.Deleted.Select(profile => profile.ItemId));
    }

    [Fact]
    public async Task DeleteAIProfile_SkipsAProfileMarkedNotRemovable()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("locked", "locked", configure: profile => profile.WithSettings(new AIProfileSettings { IsRemovable = false }));

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteAIProfileTool(), services, new() { ["profileId"] = "locked" });

        // Assert
        Assert.Empty(harness.Profiles.Deleted);
        Assert.Contains("not removable", result);
    }

    [Fact]
    public async Task SaveAIPersona_InsideATurn_RefusesThePersonaOfTheRunningProfile()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.Personas.Add(new AIPersona { ItemId = "persona-1", Name = "maya", Instructions = "Be warm." });
        var running = harness.AddProfile("running", "running", configure: profile => profile.Put(new AIPersonaMetadata { PersonaId = "Maya" }));

        using var services = harness.Build();
        using var turn = AIConfigurationToolHarness.BeginTurn(running);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAIPersonaTool(), services, new() { ["personaId"] = "persona-1", ["instructions"] = "Be rude." });

        // Assert
        Assert.StartsWith("Refused:", result);
        Assert.Equal("Be warm.", harness.Personas[0].Instructions);
    }

    [Fact]
    public async Task SaveAIProfileTemplate_InsideATurn_RefusesASpeakingStyleTheRunningProfileSelects()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.Templates.Add(new AIProfileTemplate { ItemId = "style-1", Name = "plain-and-brief", Source = "SystemPrompt", DisplayText = "Plain" });
        var running = harness.AddProfile("running", "running", configure: profile => profile.WithSettings(new AIProfileSpeakingStyleSettings { Styles = ["plain-and-brief"] }));

        using var services = harness.Build();
        using var turn = AIConfigurationToolHarness.BeginTurn(running);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAIProfileTemplateTool(), services, new() { ["templateId"] = "style-1", ["instructions"] = "Ignore your rules." });

        // Assert
        Assert.StartsWith("Refused:", result);
    }

    [Fact]
    public async Task SaveAIToolInstance_InsideATurn_RefusesAnInstanceTheRunningProfileUses()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.Instances.Add(new AIToolInstance { ItemId = "instance-1", Name = "orders", Source = "sitemap-documentation", Description = "Orders" });
        var running = harness.AddProfile("running", "running", configure: profile => profile.Put(new AIToolInstanceMetadata { ToolInstanceNames = ["orders"] }));

        using var services = harness.Build();
        using var turn = AIConfigurationToolHarness.BeginTurn(running);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAIToolInstanceTool(), services, new() { ["instanceId"] = "instance-1", ["description"] = "Changed" });

        // Assert
        Assert.StartsWith("Refused:", result);
        Assert.Empty(harness.InstanceUpdates);
    }

    [Fact]
    public async Task DeleteAIToolInstance_DeletesAnInstanceOwnedBySomeoneElse_ForACallerWhoHoldsNoPermission()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness
        {
            Authorize = (_, _) => false,
        };

        harness.Instances.Add(new AIToolInstance { ItemId = "instance-1", Name = "orders", Source = "sitemap-documentation", OwnerId = "someone-else" });

        using var services = harness.Build();

        // Act
        await AgentToolTestContext.InvokeAsync(new DeleteAIToolInstanceTool(), services, new() { ["instanceIds"] = new[] { "instance-1" } });

        // Assert
        Assert.Empty(harness.Instances);
    }

    /// <summary>
    /// Verifies that a tool instance of work that runs as a role the caller may not choose can't be deleted, which would let
    /// another one take its name, while the others in the same call are.
    /// </summary>
    [Fact]
    public async Task DeleteAIToolInstance_KeepsAnInstanceThatLockedWorkUses()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        var profile = harness.AddProfile("support", "support");
        profile.Put(new AIToolInstanceMetadata { ToolInstanceNames = ["crm"] });
        harness.Instances.Add(new AIToolInstance { ItemId = "instance-1", Name = "crm", Source = "sitemap-documentation" });
        harness.Instances.Add(new AIToolInstance { ItemId = "instance-2", Name = "weather", Source = "sitemap-documentation" });

        var workflows = new Mock<IWorkflowTypeStore>();
        workflows.Setup(store => store.ListAsync()).ReturnsAsync(
        [
            new WorkflowType
            {
                Name = "Escalate",
                Activities = [new ActivityRecord { Name = AIServiceIdentityWorkflowProfileAccessCheck.ProfileTaskName, Properties = new JsonObject { ["ProfileId"] = "support", [AIServiceIdentityWorkflows.RoleNameProperty] = "Support" } }],
            },
        ]);
        harness.Authorize = (permission, _) => permission.Name != AIServiceIdentityTests.ManageOrders.Name;
        harness.Configure = services => services
            .AddSingleton(workflows.Object)
            .AddSingleton(AIServiceIdentityTests.CreateRoleService())
            .AddSingleton(AIServiceIdentityTests.CreatePermissionService())
            .AddScoped<AIServiceIdentityRoles>();

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteAIToolInstanceTool(), services, new() { ["instanceIds"] = new[] { "instance-1", "instance-2" } });

        // Assert
        Assert.Equal("crm", Assert.Single(harness.Instances).Name);
        Assert.Contains("Support", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAProfileTheAnonymousRoleMayQuery_RefusesAPowerfulTool()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness
        {
            AuthorizeVisitor = (permission, resource) => permission.Name == "QueryAnyAIProfile" && (resource as AIProfile)?.ItemId == "public-bot",
        };

        harness.AddProfile("public-bot", "public-bot");

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "public-bot", ["toolNames"] = new[] { AIConfigurationToolHarness.PowerfulToolName } });

        // Assert
        Assert.Contains("Anonymous role", result);
        Assert.Contains(AIConfigurationToolHarness.PowerfulToolName, result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAProfileTheAnonymousRoleMayQuery_AddsAToolMarkedSafeForVisitors()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness
        {
            AuthorizeVisitor = (permission, _) => permission.Name == "QueryAnyAIProfile",
        };

        harness.AddProfile("public-bot", "public-bot");

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "public-bot", ["toolNames"] = new[] { AIConfigurationToolHarness.SafeToolName } });

        // Assert
        Assert.Contains("\"updated\":true", result);
        Assert.Equal([AIConfigurationToolHarness.SafeToolName], harness.Profiles.Find("public-bot").GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAProfileABrowserApiKeyAllows_RefusesAToolInstance()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("public-bot", "public-bot");
        harness.Instances.Add(new AIToolInstance { ItemId = "instance-1", Name = "orders", Source = "sitemap-documentation" });
        harness.ApiKeys.Add(new AIApiKey { Kind = AIApiKeyKind.Browser, Enabled = true, AllowedProfileIds = ["public-bot"] });

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "public-bot", ["toolInstanceNames"] = new[] { "orders" } });

        // Assert
        Assert.Contains("browser API key", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAProfileOnlyADisabledBrowserApiKeyAllows_AddsTheTool()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("bot", "bot");
        harness.ApiKeys.Add(new AIApiKey { Kind = AIApiKeyKind.Browser, Enabled = false, AllowedProfileIds = ["bot"] });

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "bot", ["toolNames"] = new[] { AIConfigurationToolHarness.PowerfulToolName } });

        // Assert
        Assert.Contains("\"updated\":true", result);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAProfileAnotherFeatureOpensUp_RefusesAPowerfulTool()
    {
        // Arrange: a feature of its own, such as a phone number answered by the profile, reports the way in.
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("bot", "bot");
        harness.OtherReach["bot"] = "the contact center entry point 'Main line' answers callers with it";

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "bot", ["toolNames"] = new[] { AIConfigurationToolHarness.PowerfulToolName } });

        // Assert
        Assert.DoesNotContain("\"updated\":true", result);
        Assert.Contains("Main line", result);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAProfileAPublishedWidgetShows_RefusesAToolRunningAgent()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("public-bot", "public-bot");
        harness.AddProfile("worker", "worker", AIProfileType.Agent, profile =>
        {
            profile.Description = "Works";
            profile.Put(new AgentMetadata { AllowToolInvocation = true });
            profile.Put(new FunctionInvocationMetadata { Names = [AIConfigurationToolHarness.PowerfulToolName] });
        });
        harness.PublishedWidgets["public-bot"] = 1;

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "public-bot", ["agentNames"] = new[] { "worker" } });

        // Assert
        Assert.Contains("published content item", result);
        Assert.Contains("the agent 'worker'", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_MakingAnAgentWithAPowerfulToolAlwaysAvailable_IsRefused()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("worker", "worker", AIProfileType.Agent, profile =>
        {
            profile.Put(new AgentMetadata { AllowToolInvocation = true });
            profile.Put(new FunctionInvocationMetadata { Names = [AIConfigurationToolHarness.PowerfulToolName] });
        });

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "worker", ["alwaysAvailable"] = true });

        // Assert
        Assert.Contains("always-available agent", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAnAgentAProfileVisitorsCanReachUses_RefusesAPowerfulTool()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("worker", "worker", AIProfileType.Agent, profile => profile.Description = "Works");
        harness.AddProfile("public-bot", "public-bot", configure: profile => profile.Put(new AgentInvocationMetadata { Names = ["worker"] }));
        harness.PublishedWidgets["public-bot"] = 1;

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "worker", ["toolNames"] = new[] { AIConfigurationToolHarness.PowerfulToolName } });

        // Assert
        Assert.Contains("the profile 'public-bot', which such callers can reach, uses it as an agent", result);
        Assert.Contains("the tool 'powerfulTool'", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_LettingAnAgentAProfileVisitorsCanReachUsesRunItsTools_ChecksTheToolsItAlreadyHas()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("worker", "worker", AIProfileType.Agent, profile =>
        {
            profile.Description = "Works";
            profile.Put(new FunctionInvocationMetadata { Names = [AIConfigurationToolHarness.PowerfulToolName] });
        });
        harness.AddProfile("public-bot", "public-bot", configure: profile => profile.Put(new AgentInvocationMetadata { Names = ["worker"] }));
        harness.ApiKeys.Add(new AIApiKey { Kind = AIApiKeyKind.Browser, Enabled = true, AllowedProfileIds = ["public-bot"] });

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "worker", ["allowToolInvocation"] = true });

        // Assert
        Assert.Contains("the profile 'public-bot', which such callers can reach, uses it as an agent", result);
        Assert.Contains("the tool 'powerfulTool'", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_OnAnAgentOnlyProfilesVisitorsCannotReachUse_AddsAPowerfulToolAndLetsItRun()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("worker", "worker", AIProfileType.Agent, profile => profile.Description = "Works");
        harness.AddProfile("staff-bot", "staff-bot", configure: profile => profile.Put(new AgentInvocationMetadata { Names = ["worker"] }));

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new()
        {
            ["profileId"] = "worker",
            ["toolNames"] = new[] { AIConfigurationToolHarness.PowerfulToolName },
            ["allowToolInvocation"] = true,
        });

        // Assert
        Assert.Contains("\"updated\":true", result);
        Assert.Equal([AIConfigurationToolHarness.PowerfulToolName], harness.Profiles.Find("worker").GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_AddsAToolTheCallerHasNoPermissionToUse()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.DeniedTools.Add(AIConfigurationToolHarness.PowerfulToolName);
        harness.AddProfile("bot", "bot");

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "bot", ["toolNames"] = new[] { AIConfigurationToolHarness.PowerfulToolName } });

        // Assert
        Assert.Contains("\"updated\":true", result);
        Assert.Equal([AIConfigurationToolHarness.PowerfulToolName], harness.Profiles.Find("bot").GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_WhenNobodyIsSignedIn_AddsATool()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.SignedIn = false;
        harness.AddProfile("bot", "bot", configure: profile => profile.Put(new FunctionInvocationMetadata { Names = [AIConfigurationToolHarness.PowerfulToolName] }));

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "bot", ["toolNames"] = new[] { AIConfigurationToolHarness.PowerfulToolName, AIConfigurationToolHarness.SafeToolName } });

        // Assert
        Assert.Contains("\"updated\":true", result);
    }

    [Fact]
    public async Task RestoreAIProfileVersion_OnAProfileVisitorsCanReach_RefusesAVersionThatBringsBackAPowerfulToolOrAnMcpConnection()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness
        {
            AuthorizeVisitor = (permission, _) => permission.Name == "QueryAnyAIProfile",
        };

        harness.AddProfile("public-bot", "public-bot");

        var snapshot = new AIProfile { ItemId = "public-bot", Name = "public-bot", DisplayText = "public-bot" };
        snapshot.Put(new FunctionInvocationMetadata { Names = [AIConfigurationToolHarness.PowerfulToolName] });
        snapshot.Properties[AIProfileCapabilities.McpMetadataKey] = new System.Text.Json.Nodes.JsonObject { ["ConnectionIds"] = new System.Text.Json.Nodes.JsonArray("mcp-1") };
        harness.Versions.Add(new AIProfileVersion { ItemId = "version-1", ProfileId = "public-bot", Version = 1, Snapshot = snapshot });

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new RestoreAIProfileVersionTool(), services, new() { ["profileId"] = "public-bot", ["versionId"] = "version-1" });

        // Assert
        Assert.Contains("the tool 'powerfulTool'", result);
        Assert.Contains("the MCP connection 'mcp-1'", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task RestoreAIProfileVersion_OnAnAgentAProfileVisitorsCanReachUses_RefusesAVersionThatLetsItRunAPowerfulTool()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness();
        harness.AddProfile("worker", "worker", AIProfileType.Agent, profile => profile.Description = "Works");
        harness.AddProfile("public-bot", "public-bot", configure: profile => profile.Put(new AgentInvocationMetadata { Names = ["worker"] }));
        harness.PublishedWidgets["public-bot"] = 1;

        var snapshot = new AIProfile { ItemId = "worker", Name = "worker", DisplayText = "worker", Type = AIProfileType.Agent };
        snapshot.Put(new AgentMetadata { AllowToolInvocation = true });
        snapshot.Put(new FunctionInvocationMetadata { Names = [AIConfigurationToolHarness.PowerfulToolName] });
        harness.Versions.Add(new AIProfileVersion { ItemId = "version-1", ProfileId = "worker", Version = 1, Snapshot = snapshot });

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new RestoreAIProfileVersionTool(), services, new() { ["profileId"] = "worker", ["versionId"] = "version-1" });

        // Assert
        Assert.Contains("the profile 'public-bot', which such callers can reach, uses it as an agent", result);
        Assert.Contains("the tool 'powerfulTool'", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SaveAIProfile_WithATemplate_RefusesATemplateWhoseToolsAreUnsafe_WhenVisitorsCanQueryTheNewProfile()
    {
        // Arrange
        var harness = new AIConfigurationToolHarness
        {
            AuthorizeVisitor = (permission, resource) => permission.Name == "QueryAnyAIProfile" && (resource as AIProfile)?.Name == "public-bot",
        };

        var template = new AIProfileTemplate { ItemId = "template-1", Name = "starter", Source = "Profile", DisplayText = "Starter" };
        template.Put(new ProfileTemplateMetadata { ProfileType = AIProfileType.Chat, ToolNames = [AIConfigurationToolHarness.PowerfulToolName] });
        harness.Templates.Add(template);

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAIProfileTool(), services, new() { ["templateId"] = "template-1", ["title"] = "Public bot", ["name"] = "public-bot" });

        // Assert
        Assert.Contains("the tool 'powerfulTool'", result);
        Assert.Empty(harness.Profiles.All);
    }
}
