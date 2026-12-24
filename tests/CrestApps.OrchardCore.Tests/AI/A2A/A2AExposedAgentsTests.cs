using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AI.A2A;

public sealed class A2AExposedAgentsTests
{
    private static readonly AIProfile _billing = CreateAgent("billing");
    private static readonly AIProfile _research = CreateAgent("research");

    private static ClaimsPrincipal Caller { get; } = new(new ClaimsIdentity("Test"));

    [Fact]
    public async Task ASiteThatPickedNoAgents_ExposesNone()
    {
        // Arrange
        using var services = CreateServices(new A2AHostSettings(), (_, _) => true);

        // Act
        var agents = await A2AExposedAgents.GetAsync(services, Caller, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(agents);
    }

    [Fact]
    public async Task OnlyThePickedAgentsTheCallerMayChatWith_AreExposed()
    {
        // Arrange
        using var picked = CreateServices(new A2AHostSettings { Agents = ["Billing"] }, (_, _) => true);
        using var all = CreateServices(new A2AHostSettings { ExposeAllAgents = true }, (_, resource) => resource is AIProfile { Name: "research" });

        // Act
        var pickedAgents = await A2AExposedAgents.GetAsync(picked, Caller, TestContext.Current.CancellationToken);
        var allAgents = await A2AExposedAgents.GetAsync(all, Caller, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["billing"], pickedAgents.Select(agent => agent.Name));
        Assert.Equal(["research"], allAgents.Select(agent => agent.Name));
    }

    /// <summary>
    /// Verifies that exposing all agents leaves out an agent built into the application, on both hosts, and that picking
    /// it by name exposes it.
    /// </summary>
    [Theory]
    [InlineData(true, true, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, false, false)]
    public async Task ExposingAllAgents_LeavesOutTheBuiltInOnes(bool isBuiltIn, bool exposesAll, bool isPicked, bool expected)
    {
        // Arrange
        var agent = new AIProfile { Name = "pdf-agent", Type = AIProfileType.Agent };
        agent.Put(new AgentMetadata { IsSystem = isBuiltIn });
        string[] picked = isPicked ? ["PDF-agent"] : ["research"];
        var mcpOptions = new McpServerOptions { AuthenticationType = McpServerAuthenticationType.None, ExposeAllAgents = exposesAll, Agents = picked };

        // Act
        var isOnA2A = A2AExposedAgents.IsExposed(new A2AHostSettings { ExposeAllAgents = exposesAll, Agents = picked }, agent);
        var mcpReach = await new McpServerAIProfileReachProvider(Mock.Of<IOptionsMonitor<McpServerOptions>>(monitor => monitor.CurrentValue == mcpOptions)).GetReachAsync(agent, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, isOnA2A);
        Assert.Equal(expected, mcpReach.Count > 0);
    }

    [Fact]
    public async Task TheSettingsPage_LetsOnlyAUserWhoMayPickEveryToolExposeEveryAgent()
    {
        // Arrange
        var settings = new A2AHostSettings();
        var driver = CreateDriver(permission => permission.Name != "AccessAnyAITool");
        var updater = PostedFormUpdateModel.CreateContext(new A2AHostSettingsViewModel { ExposeAllAgents = true, SelectedAgentNames = ["billing"] });

        // Act
        await driver.UpdateAsync(new SiteSettings(), settings, updater);

        // Assert
        Assert.False(settings.ExposeAllAgents);
        Assert.Equal(["billing"], settings.Agents);
    }

    [Fact]
    public async Task TheSettingsPage_ExposesOnlyAgentsThatExistAndTheEditorMayChatWith_AndKeepsTheOthers()
    {
        // Arrange: research was exposed by someone with more access. Its own rule lets in only holders of a permission the
        // editor doesn't hold, while billing lets anyone in.
        var research = CreateAgent("research");
        research.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["ManageResearch"] });
        var settings = new A2AHostSettings { Agents = ["research", "deleted"] };
        var driver = CreateDriver((permission, _) => permission.Name is not ("ManageResearch" or "AccessAnyAIAgent"), _billing, research);
        var updater = PostedFormUpdateModel.CreateContext(new A2AHostSettingsViewModel { SelectedAgentNames = ["billing", "made-up"] });

        // Act
        await driver.UpdateAsync(new SiteSettings(), settings, updater);

        // Assert
        Assert.Equal(["billing", "research"], settings.Agents.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Verifies that the settings page names an agent the editor may not chat with only when it is exposed already.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSettingsPage_ListsAnAgentTheEditorMayNotChatWith_OnlyWhenItIsExposed(bool isExposed)
    {
        // Arrange
        var research = CreateAgent("research");
        research.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["ManageResearch"] });
        var driver = CreateDriver((permission, _) => permission.Name is not ("ManageResearch" or "AccessAnyAIAgent"), _billing, research);

        // Act
        var result = await driver.EditAsync(new SiteSettings(), new A2AHostSettings { Agents = isExposed ? ["research"] : [] }, new BuildEditorContext(Mock.Of<IShape>(), AIConstants.AISettingsGroupId, isNew: false, string.Empty, Mock.Of<IShapeFactory>(), null, new PostedFormUpdateModel(new object())));
        var model = Assert.Single(await DisplayResultModels.BuildAsync<A2AHostSettingsViewModel>(result));

        // Assert
        Assert.Equal(isExposed ? ["billing", "research"] : ["billing"], model.Agents.Select(agent => agent.Name));
        Assert.All(model.Agents, agent => Assert.Equal(agent.Name == "research", agent.IsLocked));
    }

    /// <summary>
    /// Verifies that posting the settings page back as it was built keeps the exposed agents, for code that reads the
    /// editor's model instead of the page's checkboxes.
    /// </summary>
    [Fact]
    public async Task TheSettingsPage_PostedBackAsItWasBuilt_KeepsTheExposedAgents()
    {
        // Arrange
        var settings = new A2AHostSettings { Agents = ["billing"] };
        var site = new SiteSettings();
        var driver = CreateDriver(_ => true);
        var result = await driver.EditAsync(site, settings, new BuildEditorContext(Mock.Of<IShape>(), AIConstants.AISettingsGroupId, isNew: false, string.Empty, Mock.Of<IShapeFactory>(), null, new PostedFormUpdateModel(new object())));
        var model = Assert.Single(await DisplayResultModels.BuildAsync<A2AHostSettingsViewModel>(result));

        // Act
        await driver.UpdateAsync(site, settings, PostedFormUpdateModel.CreateContext(new A2AHostSettingsViewModel { ExposeAllAgents = model.ExposeAllAgents, SelectedAgentNames = model.SelectedAgentNames }));

        // Assert
        Assert.Equal(["billing"], settings.Agents);
    }

    [Fact]
    public void ARequestForAnAgentTheCallerMayNotUse_IsNotFound_NotAnotherAgent()
    {
        var (profile, error) = A2AExposedAgents.SelectAgent([_billing], "research");

        Assert.Null(profile);
        Assert.Equal(A2AExposedAgents.NotFoundMessage, error);
        Assert.Same(_billing, A2AExposedAgents.SelectAgent([_billing], "billing").Profile);
        Assert.Same(_billing, A2AExposedAgents.SelectAgent([_billing, _research], null).Profile);
        Assert.Null(A2AExposedAgents.SelectAgent([], null).Profile);
    }

    private static ServiceProvider CreateServices(A2AHostSettings settings, Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize)
    {
        var site = new SiteSettings();
        site.Put(settings);
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync([_billing, _research]);

        // The agents let anyone use them, so only the exposure and the query permission decide here.
        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(siteService.Object)
            .AddSingleton(profiles.Object)
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService(authorize))
            .AddScoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>()
            .BuildServiceProvider();
    }

    private static AIProfile CreateAgent(string name)
    {
        var agent = new AIProfile { ItemId = name, Name = name, Type = AIProfileType.Agent };
        agent.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Anyone });

        return agent;
    }

    private static A2AHostSettingsDisplayDriver CreateDriver(Func<global::OrchardCore.Security.Permissions.Permission, bool> authorize)
        => CreateDriver((permission, _) => authorize(permission));

    private static A2AHostSettingsDisplayDriver CreateDriver(Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize, params AIProfile[] agents)
    {
        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync(agents.Length > 0 ? agents : [_billing, _research]);
        var authorization = new FakeAuthorizationService(authorize);

        return new A2AHostSettingsDisplayDriver(
            profiles.Object,
            authorization,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = Caller, RequestServices = AgentGateTestServices.Create(authorization) } });
    }
}
