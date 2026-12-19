using CrestApps.Core;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using ShopAgentStartup = CrestApps.OrchardCore.AgenticCommerce.AIAgentStartup;
using VisitorHelpAgentStartup = CrestApps.OrchardCore.Scheduling.AIAgentStartup;
using LearningAgentStartup = CrestApps.OrchardCore.Learning.AI.AIAgentStartup;
using WorkforceAgentStartup = CrestApps.OrchardCore.Workforce.AIAgentStartup;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Who may call an agent: agent profiles get a "Who may use it" card (their own permission by default), and the agents
/// the features define for visitors who are not signed in are open to anyone.
/// </summary>
public sealed class AIAgentAccessTests
{
    [Fact]
    public void Edit_OnAProfileThatIsNotAnAgent_ShowsNoRule()
    {
        // Act
        var result = CreateDriver().Edit(new AIProfile { ItemId = "p1", Name = "support", Type = AIProfileType.Chat }, null);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task Edit_OnAnAgent_ShowsItsOwnPermission()
    {
        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<AIToolAccessRuleViewModel>(
            CreateDriver().Edit(new AIProfile { ItemId = "p1", Name = "billing", Type = AIProfileType.Agent }, null)));

        // Assert
        Assert.Equal(AIToolCallers.Default, model.Callers);
        Assert.Equal("AccessAIAgent_billing", model.DefaultPermissionName);
        Assert.False(model.ShowKind);
    }

    [Fact]
    public async Task UpdateAsync_SavesTheAgentsRule()
    {
        // Arrange
        var profile = new AIProfile { ItemId = "p1", Name = "billing", Type = AIProfileType.Agent };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.SignedInUsers });

        // Act
        await CreateDriver().UpdateAsync(profile, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.True(profile.TryGet<AIAgentAccessMetadata>(out var access));
        Assert.Equal(AIToolCallers.SignedInUsers, access.Callers);
    }

    [Fact]
    public async Task UpdateAsync_AnUnknownPermission_IsRefused()
    {
        // Arrange
        var profile = new AIProfile { ItemId = "p1", Name = "billing", Type = AIProfileType.Agent };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = ["NoSuchPermission"] });

        // Act
        await CreateDriver().UpdateAsync(profile, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Theory]
    [InlineData(typeof(ShopAgentStartup), ShopAgentStartup.AgentName)]
    [InlineData(typeof(VisitorHelpAgentStartup), VisitorHelpAgentStartup.AgentName)]
    public void TheAgentsForVisitors_AreOpenToAnyone(Type startupType, string agentName)
    {
        // Arrange
        var services = new ServiceCollection();
        var constructor = startupType.GetConstructors().Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        // Act
        ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);

        // Assert
        var options = services.BuildServiceProvider().GetRequiredService<IOptions<AIAgentOptions>>().Value;
        Assert.Equal(AIToolCallers.Anyone, options.Agents[agentName].Callers);
    }

    [Fact]
    public async Task UpdateAsync_MoreCallers_NeedsAccessAnyAIAgent()
    {
        // Arrange
        var refused = new AIProfile { ItemId = "p1", Name = "billing", Type = AIProfileType.Agent };
        var allowed = new AIProfile { ItemId = "p2", Name = "billing2", Type = AIProfileType.Agent };
        var refusedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.SignedInUsers });
        var allowedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.SignedInUsers });

        // Act
        await CreateDriver(AIToolAccessRuleEditorTestFactory.ManageOrders.Name).UpdateAsync(refused, refusedContext);
        await CreateDriver(AIPermissions.AccessAnyAIAgent.Name).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        Assert.Equal(AIToolCallers.Default, refused.GetOrCreate<AIAgentAccessMetadata>().Callers);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        Assert.Equal(AIToolCallers.SignedInUsers, allowed.GetOrCreate<AIAgentAccessMetadata>().Callers);
    }

    [Theory]
    [InlineData(typeof(LearningAgentStartup), LearningAgentStartup.AgentName)]
    [InlineData(typeof(WorkforceAgentStartup), WorkforceAgentStartup.MyWorkAgentName)]
    public void TheAgentsThatServeOnlyTheCallersOwnData_AreOpenToSignedInUsers(Type startupType, string agentName)
    {
        // Arrange
        var services = new ServiceCollection();
        var constructor = startupType.GetConstructors().Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        // Act
        ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);

        // Assert
        var options = services.BuildServiceProvider().GetRequiredService<IOptions<AIAgentOptions>>().Value;
        Assert.Equal(AIToolCallers.SignedInUsers, options.Agents[agentName].Callers);
    }

    private static AIProfileAgentAccessDisplayDriver CreateDriver(string held = "*")
        => new(AIToolAccessRuleEditorTestFactory.Create(held), new PassThroughStringLocalizer<AIProfileAgentAccessDisplayDriver>());
}
