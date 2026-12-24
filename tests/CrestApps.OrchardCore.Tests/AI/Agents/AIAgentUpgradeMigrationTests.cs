using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Interactions.Migrations;
using CrestApps.OrchardCore.AI.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// Some AI tools needed only the AI feature before 3.0.0 and now need Orchard Core AI Agent too. The upgrade turns AI
/// Agent on once per tenant, and only on a site whose stored configuration names one of them: an AI profile, a chat
/// interaction, or the MCP Server or WebMCP tool list. A site that never used them, and a site that turns AI or one of
/// those modules on later, keeps AI Agent as it is.
/// </summary>
public sealed class AIAgentUpgradeMigrationTests
{
    [Fact]
    public async Task UsesTheTools_WhenASavedProfileSelectsOne_IsTrue()
    {
        // Arrange
        var profile = new AIProfile { ItemId = "p1" };
        profile.Put(new FunctionInvocationMetadata { Names = ["listUsers", "staffFind"] });

        // Act
        var result = await AIAgentUpgradeMigrations.UsesTheToolsAsync(Services(profiles: [profile]));

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task UsesTheTools_WhenAProfileRunsOneAfterTheSession_IsTrue()
    {
        // Arrange: the post-session tools are kept by another feature, under its own settings.
        var profile = new AIProfile { ItemId = "p1" };
        profile.Properties["PostSessionSettings"] = new JsonObject { ["ToolNames"] = new JsonArray("createTicket") };

        // Act
        var result = await AIAgentUpgradeMigrations.UsesTheToolsAsync(Services(profiles: [profile]));

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task UsesTheTools_WhenAChatInteractionSelectsOne_IsTrue()
    {
        // Arrange
        var interaction = new ChatInteraction { ItemId = "c1", ToolNames = ["findCalendarEvents"] };

        // Act
        var result = await ChatInteractionAIAgentUpgradeMigrations.UsesTheToolsAsync(Interactions(interaction));

        // Assert
        Assert.True(result);
    }

    [Theory]
    [InlineData("McpServerSettings")]
    [InlineData("WebMcpSettings")]
    public async Task UsesTheTools_WhenAToolListNamesOne_IsTrue(string settingsName)
    {
        // Arrange
        var site = new JsonObject { [settingsName] = new JsonObject { ["Tools"] = new JsonArray("ask") } };

        // Act
        var result = await AIAgentUpgradeMigrations.UsesTheToolsAsync(Services(site: site));

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task UsesTheTools_WhenNothingNamesOne_IsFalse()
    {
        // Arrange: other tools, a system message that mentions a tool, an MCP Server that exposes every tool, and a chat
        // interaction with other tools.
        var profile = new AIProfile { ItemId = "p1" };
        profile.Put(new FunctionInvocationMetadata { Names = ["listUsers"] });
        profile.Put(new AIProfileMetadata { SystemMessage = "Use staffFind to find people." });
        var site = new JsonObject { ["McpServerSettings"] = new JsonObject { ["ExposeAllTools"] = true, ["Tools"] = new JsonArray() } };

        // Act
        var result = await AIAgentUpgradeMigrations.UsesTheToolsAsync(Services(profiles: [profile], site: site));
        var interactionResult = await ChatInteractionAIAgentUpgradeMigrations.UsesTheToolsAsync(
            Interactions(new ChatInteraction { ItemId = "c1", ToolNames = ["listContentTypesDefinitions"] }));

        // Assert
        Assert.False(result);
        Assert.False(interactionResult);
    }

    [Fact]
    public async Task CreateAsync_OnASiteThatNeverUsedTheTools_LeavesAIAgentOff()
    {
        // Arrange: AI is on, AI Agent is off, and nothing names one of the tools, as on a site that turns AI or one of
        // those modules on after the upgrade.
        var features = new Mock<IShellFeaturesManager>();
        features.Setup(manager => manager.GetEnabledFeaturesAsync())
            .ReturnsAsync(new[] { Mock.Of<IFeatureInfo>(feature => feature.Id == AIFeatureIds.Area) });

        var migration = new AIAgentUpgradeMigrations(Settings(TenantState.Running), features.Object, Services());

        // Act
        var version = await migration.CreateAsync();

        // Assert
        Assert.Equal(1, version);
        features.Verify(manager => manager.UpdateFeaturesAsync(It.IsAny<IEnumerable<IFeatureInfo>>(), It.IsAny<IEnumerable<IFeatureInfo>>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhenAIAgentIsAlreadyOn_ReadsNothingAndRecordsItself()
    {
        // Arrange
        var features = new Mock<IShellFeaturesManager>();
        features.Setup(manager => manager.GetEnabledFeaturesAsync())
            .ReturnsAsync(new[] { Mock.Of<IFeatureInfo>(feature => feature.Id == AIFeatureIds.Agent) });
        var profiles = new Mock<IAIProfileStore>();
        var services = new ServiceCollection().AddSingleton(profiles.Object).BuildServiceProvider();

        // Act
        var version = await new AIAgentUpgradeMigrations(Settings(TenantState.Running), features.Object, services).CreateAsync();

        // Assert
        Assert.Equal(1, version);
        profiles.Verify(store => store.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WhileANewSiteIsSetUp_RecordsItself()
    {
        // Act
        var version = await new AIAgentUpgradeMigrations(Settings(TenantState.Initializing), new Mock<IShellFeaturesManager>().Object, Services()).CreateAsync();

        // Assert
        Assert.Equal(1, version);
    }

    [Fact]
    public async Task NeedsEnabling_OnARunningSiteWithoutAIAgent_IsTrue()
    {
        // Act
        var result = await FeatureUpgradeMigrations.NeedsEnablingAsync(Settings(TenantState.Running), Features(AIFeatureIds.Area), AIFeatureIds.Agent);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task NeedsEnabling_WhenAIAgentIsAlreadyOn_IsFalse()
    {
        // Act
        var result = await FeatureUpgradeMigrations.NeedsEnablingAsync(Settings(TenantState.Running), Features(AIFeatureIds.Area, AIFeatureIds.Agent), AIFeatureIds.Agent);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task NeedsEnabling_WhileANewSiteIsSetUp_IsFalse()
    {
        // Act
        var result = await FeatureUpgradeMigrations.NeedsEnablingAsync(Settings(TenantState.Initializing), Features(AIFeatureIds.Area), AIFeatureIds.Agent);

        // Assert
        Assert.False(result);
    }

    private static ICatalog<ChatInteraction> Interactions(params ChatInteraction[] interactions)
    {
        var catalog = new Mock<ICatalog<ChatInteraction>>();
        catalog.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(interactions);

        return catalog.Object;
    }

    private static ServiceProvider Services(AIProfile[] profiles = null, JsonObject site = null)
    {
        var services = new ServiceCollection();

        var profileStore = new Mock<IAIProfileStore>();
        profileStore.Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(profiles ?? []);
        services.AddSingleton(profileStore.Object);

        var siteSettings = new Mock<ISite>();
        siteSettings.Setup(value => value.Properties).Returns(site ?? new JsonObject());
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(siteSettings.Object);
        services.AddSingleton(siteService.Object);

        return services.BuildServiceProvider();
    }

    private static ShellSettings Settings(TenantState state)
        => new()
        {
            Name = "Default",
            State = state,
        };

    private static IShellFeaturesManager Features(params string[] enabled)
    {
        var manager = new Mock<IShellFeaturesManager>();
        manager.Setup(candidate => candidate.GetEnabledFeaturesAsync())
            .ReturnsAsync(enabled.Select(id => Mock.Of<IFeatureInfo>(feature => feature.Id == id)).ToArray());

        return manager.Object;
    }
}
