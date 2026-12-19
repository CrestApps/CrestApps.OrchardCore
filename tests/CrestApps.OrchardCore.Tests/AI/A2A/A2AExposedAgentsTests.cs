using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AI.A2A;

public sealed class A2AExposedAgentsTests
{
    private static readonly AIProfile _billing = new() { ItemId = "billing", Name = "billing", Type = AIProfileType.Agent };
    private static readonly AIProfile _research = new() { ItemId = "research", Name = "research", Type = AIProfileType.Agent };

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

    private static ServiceProvider CreateServices(A2AHostSettings settings, Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize)
    {
        var site = new SiteSettings();
        site.Put(settings);
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync([_billing, _research]);

        return new ServiceCollection()
            .AddSingleton(siteService.Object)
            .AddSingleton(profiles.Object)
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService(authorize))
            .BuildServiceProvider();
    }

    private static A2AHostSettingsDisplayDriver CreateDriver(Func<global::OrchardCore.Security.Permissions.Permission, bool> authorize)
    {
        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync([_billing, _research]);

        return new A2AHostSettingsDisplayDriver(
            profiles.Object,
            new FakeAuthorizationService((permission, _) => authorize(permission)),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = Caller } });
    }
}
