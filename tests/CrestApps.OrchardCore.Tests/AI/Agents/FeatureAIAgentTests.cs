using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Handlers;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using InventoryAgentStartup = CrestApps.OrchardCore.Inventory.AIAgentStartup;
using InventoryAIToolsStartup = CrestApps.OrchardCore.Inventory.AIToolsStartup;
using PurchaseOrdersAIToolsStartup = CrestApps.OrchardCore.Inventory.PurchaseOrdersAIToolsStartup;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// A feature's agent is listed as an On demand agent that can be ticked, with only the tools that are on; a chat offers
/// only the agents the person chatting may use; and an agent's permission is checked by its name.
/// </summary>
public sealed class FeatureAIAgentTests
{
    [Fact]
    public async Task TheInventoryAgent_IsListedOnDemand_AndCanBeTicked()
    {
        // Arrange
        var provider = CreateProvider(typeof(InventoryAIToolsStartup), typeof(InventoryAgentStartup));

        // Act
        var agents = await provider.GetProfilesAsync(AIProfileType.Agent, TestContext.Current.CancellationToken);

        // Assert
        var agent = Assert.Single(agents);
        Assert.Equal(InventoryAgentStartup.AgentName, agent.Name);
        Assert.Equal(AIProfileType.Agent, agent.Type);
        Assert.False(string.IsNullOrWhiteSpace(agent.Description));
        Assert.StartsWith(FeatureAIAgentProvider.ItemIdPrefix, agent.ItemId, StringComparison.Ordinal);
        Assert.True(agent.TryGet<AgentMetadata>(out var metadata));
        Assert.Equal(AgentAvailability.OnDemand, metadata.Availability);
        Assert.True(metadata.AllowToolInvocation);
        Assert.True(agent.IsUserSelectableAgent());
        Assert.Null(agent.ChatDeploymentName);
    }

    [Fact]
    public async Task AnAgent_CarriesOnlyTheToolsWhoseFeaturesAreOn()
    {
        // Arrange
        var withoutPurchaseOrders = CreateProvider(typeof(InventoryAIToolsStartup), typeof(InventoryAgentStartup));
        var withPurchaseOrders = CreateProvider(typeof(InventoryAIToolsStartup), typeof(PurchaseOrdersAIToolsStartup), typeof(InventoryAgentStartup));

        // Act
        var without = Assert.Single(await withoutPurchaseOrders.GetProfilesAsync(AIProfileType.Agent, TestContext.Current.CancellationToken));
        var with = Assert.Single(await withPurchaseOrders.GetProfilesAsync(AIProfileType.Agent, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(9, without.GetOrCreate<FunctionInvocationMetadata>().Names.Length);
        Assert.DoesNotContain("listPurchaseOrders", without.GetOrCreate<FunctionInvocationMetadata>().Names);
        Assert.Equal(16, with.GetOrCreate<FunctionInvocationMetadata>().Names.Length);
        Assert.Contains("listPurchaseOrders", with.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task AnAgentWithNoneOfItsToolsOn_IsNotListed()
    {
        // Arrange
        var provider = CreateProvider(typeof(InventoryAgentStartup));

        // Act
        var agents = await provider.GetProfilesAsync(AIProfileType.Agent, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(agents);
    }

    [Fact]
    public async Task AnAgentWithOnlyItsSupportingToolsOn_IsNotListed()
    {
        // Arrange: the only tool that is on is one the agent marks as supporting.
        var services = new ServiceCollection();
        new InventoryAIToolsStartup(new PassThroughStringLocalizer<InventoryAIToolsStartup>()).ConfigureServices(services);
        services.AddAIAgent("lookup-agent", agent =>
        {
            agent.DisplayText = "Lookup Agent";
            agent.Description = "Looks things up.";
            agent.AddTools("listPurchaseOrders");
            agent.AddSupportingTools("listStockItems");
        });
        services.AddAIAgent("stock-agent", agent =>
        {
            agent.DisplayText = "Stock Agent";
            agent.Description = "Works with stock.";
            agent.AddTools("adjustStock");
            agent.AddSupportingTools("listStockItems");
        });
        var serviceProvider = services.BuildServiceProvider();
        var provider = new FeatureAIAgentProvider(
            serviceProvider.GetRequiredService<IOptions<AIAgentOptions>>(),
            serviceProvider.GetRequiredService<IOptions<AIToolDefinitionOptions>>());

        // Act
        var agents = await provider.GetProfilesAsync(AIProfileType.Agent, TestContext.Current.CancellationToken);

        // Assert: the stock agent has its own tool on and keeps the supporting one; the lookup agent's own tool is off.
        var agent = Assert.Single(agents);
        Assert.Equal("stock-agent", agent.Name);
        Assert.Equal(["adjustStock", "listStockItems"], agent.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task Agents_AreListedOnlyAsAgents()
    {
        // Arrange
        var provider = CreateProvider(typeof(InventoryAIToolsStartup), typeof(InventoryAgentStartup));

        // Act
        var chatProfiles = await provider.GetProfilesAsync(AIProfileType.Chat, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(chatProfiles);
    }

    [Fact]
    public async Task TheAgentsSystemMessage_HasItsInstructionsAndTheRules()
    {
        // Arrange
        var provider = CreateProvider(typeof(InventoryAIToolsStartup), typeof(InventoryAgentStartup));

        // Act
        var agent = Assert.Single(await provider.GetProfilesAsync(AIProfileType.Agent, TestContext.Current.CancellationToken));
        var systemMessage = agent.GetOrCreate<AIProfileMetadata>().SystemMessage;

        // Assert
        Assert.Contains("Inventory Agent", systemMessage, StringComparison.Ordinal);
        Assert.Contains("transferStock", systemMessage, StringComparison.Ordinal);
        Assert.Contains("Never guess an id", systemMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAgentsTools_AreCappedAtTwenty()
    {
        // Arrange
        var definition = new AIAgentDefinition("many-agent");
        definition.AddTools([.. Enumerable.Range(0, 25).Select(index => $"tool{index}")]);
        var services = new ServiceCollection();
        new InventoryAIToolsStartup(new PassThroughStringLocalizer<InventoryAIToolsStartup>()).ConfigureServices(services);

        // Act
        using var serviceProvider = services.BuildServiceProvider();
        var tools = serviceProvider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;
        definition.ToolNames.Clear();
        definition.AddTools([.. tools.Tools.Keys, .. tools.Tools.Keys.Select(name => name + "Missing")]);
        var names = FeatureAIAgentProvider.GetRegisteredToolNames(definition, tools);

        // Assert
        Assert.True(names.Length <= AIAgentDefinition.MaxToolCount);
        Assert.All(names, name => Assert.True(tools.TryGetTool(name, out _)));
    }

    [Fact]
    public async Task TheScopeHandler_KeepsEveryToolOfAFeatureAgent_AndLeavesAStoredAgentAlone()
    {
        // Arrange
        var provider = CreateProvider(typeof(InventoryAIToolsStartup), typeof(InventoryAgentStartup));
        var agent = Assert.Single(await provider.GetProfilesAsync(AIProfileType.Agent, TestContext.Current.CancellationToken));
        var stored = new AIProfile { ItemId = "stored", Name = agent.Name, Type = AIProfileType.Agent };
        stored.Put(new FunctionInvocationMetadata { Names = ["listStockItems"] });
        var handler = new FeatureAIAgentToolScopeHandler();
        var featureContext = new OrchestrationContextBuiltContext(agent, new OrchestrationContext());
        var storedContext = new OrchestrationContextBuiltContext(stored, new OrchestrationContext());

        // Act
        await handler.BuiltAsync(featureContext, TestContext.Current.CancellationToken);
        await handler.BuiltAsync(storedContext, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(agent.GetOrCreate<FunctionInvocationMetadata>().Names, featureContext.OrchestrationContext.MustIncludeTools);
        Assert.Empty(storedContext.OrchestrationContext.MustIncludeTools);
    }

    [Fact]
    public async Task AChat_OffersOnlyTheAgentsThePersonMayUse()
    {
        // Arrange
        var handler = CreateAccessHandler(new DefaultHttpContext(), allowed: ["inventory-agent"]);
        var context = CreateBuiltContext("inventory-agent", "content-agent");

        // Act
        await handler.BuiltAsync(context);

        // Assert
        Assert.Equal(["inventory-agent"], context.Context.AgentNames);
    }

    [Fact]
    public async Task AChatOfAPersonWithNoAgentPermission_GetsNoAgents()
    {
        // Arrange
        var handler = CreateAccessHandler(new DefaultHttpContext(), allowed: []);
        var context = CreateBuiltContext("inventory-agent", "content-agent");

        // Act
        await handler.BuiltAsync(context);

        // Assert
        Assert.Empty(context.Context.AgentNames);
    }

    [Fact]
    public async Task ARunWithoutAWebRequest_KeepsTheAgentsItsProfileNames()
    {
        // Arrange
        var handler = CreateAccessHandler(httpContext: null, allowed: []);
        var context = CreateBuiltContext("inventory-agent", "content-agent");

        // Act
        await handler.BuiltAsync(context);

        // Assert
        Assert.Equal(["inventory-agent", "content-agent"], context.Context.AgentNames);
    }

    [Fact]
    public async Task AFailedCheck_LeavesTheAgentOut()
    {
        // Arrange
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ThrowsAsync(new InvalidOperationException("The role store is down."));
        var handler = new AIAgentAccessCompletionContextBuilderHandler(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            authorization.Object,
            NullLogger<AIAgentAccessCompletionContextBuilderHandler>.Instance);
        var context = CreateBuiltContext("inventory-agent");

        // Act
        await handler.BuiltAsync(context);

        // Assert
        Assert.Empty(context.Context.AgentNames);
    }

    [Theory]
    [InlineData("inventory-agent", true)]
    [InlineData("content-agent", false)]
    public async Task TheAgentPermission_IsCheckedByTheAgentsName(string agentName, bool expected)
    {
        // Arrange
        var granted = AIPermissions.CreateAIAgentPermission("inventory-agent");
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == granted.Name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());
        var services = new ServiceCollection().AddSingleton(authorization.Object).BuildServiceProvider();
        var handler = new AIAgentAuthorizationHandler(services);
        var context = new AuthorizationHandlerContext([new PermissionRequirement(AIPermissions.AccessAIAgent)], new ClaimsPrincipal(), agentName);

        // Act
        await handler.HandleAsync(context);

        // Assert
        Assert.Equal(expected, context.HasSucceeded);
    }

    [Fact]
    public void TheAgentPermission_IsNamedAfterTheAgent_AndImpliedByAccessAnyAIAgent()
    {
        // Act
        var permission = AIPermissions.CreateAIAgentPermission("inventory-agent", "Inventory Agent");

        // Assert
        Assert.Equal("AccessAIAgent_inventory-agent", permission.Name);
        Assert.Equal("Access AI agent - Inventory Agent", permission.Description.Value);
        Assert.Contains(AIPermissions.AccessAnyAIAgent, permission.ImpliedBy);
        Assert.Contains(AIPermissions.AccessAnyAIAgent, AIPermissions.AccessAIAgent.ImpliedBy);
        Assert.True(AIPermissions.AccessAnyAIAgent.IsSecurityCritical);
    }

    private static FeatureAIAgentProvider CreateProvider(params Type[] startupTypes)
    {
        var services = new ServiceCollection();

        foreach (var type in startupTypes)
        {
            var constructor = type.GetConstructors().Single();
            var arguments = constructor.GetParameters()
                .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
                .ToArray();

            ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);
        }

        var serviceProvider = services.BuildServiceProvider();

        return new FeatureAIAgentProvider(
            serviceProvider.GetRequiredService<IOptions<AIAgentOptions>>(),
            serviceProvider.GetRequiredService<IOptions<AIToolDefinitionOptions>>());
    }

    private static AIAgentAccessCompletionContextBuilderHandler CreateAccessHandler(HttpContext httpContext, string[] allowed)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission == AIPermissions.AccessAIAgent) &&
                resource is string name && allowed.Contains(name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return new AIAgentAccessCompletionContextBuilderHandler(
            new HttpContextAccessor { HttpContext = httpContext },
            authorization.Object,
            NullLogger<AIAgentAccessCompletionContextBuilderHandler>.Instance);
    }

    private static AICompletionContextBuiltContext CreateBuiltContext(params string[] agentNames)
    {
        return new AICompletionContextBuiltContext(new AIProfile { Name = "assistant" }, new AICompletionContext { AgentNames = agentNames });
    }
}
