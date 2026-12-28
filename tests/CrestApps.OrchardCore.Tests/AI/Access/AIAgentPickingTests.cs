using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Handlers;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// An agent's own "Who may use it" rule decides who may pick it in an editor and who keeps it in a chat, as it decides
/// who it is offered to. Before, only the agent's own permission (<c>AccessAIAgent_{name}</c>) counted, so an agent
/// opened to a permission couldn't be picked by its holders, and a role that still held the agent's old permission could
/// pick it after its rule shut the role out.
/// </summary>
public sealed class AIAgentPickingTests
{
    private static readonly Permission _manageOrders = new("ManageTestOrders", LocalizationSource.Create("Manage orders"));

    [Fact]
    public async Task AnAgentOpenToAPermission_IsPickedByItsHolders_WithoutTheAgentsOwnPermission()
    {
        // Arrange
        var services = AgentGateTestServices.Create(new FakeAuthorizationService((permission, _) => permission.Name == _manageOrders.Name), _manageOrders);

        // Act
        var mayPick = await AIAgentPicking.MayPickAsync(services, TestSecurity.User("ana"), Agent("orders", AIToolCallers.Permissions, _manageOrders.Name), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(mayPick);
    }

    [Fact]
    public async Task TheAgentsOldPermission_NoLongerLetsARoleIn_OnceTheRuleNamesAnother()
    {
        // Arrange: the user's role still holds the agent's own permission, but not the one its rule now names.
        var services = AgentGateTestServices.ForAgents("orders");

        // Act
        var mayPick = await AIAgentPicking.MayPickAsync(services, TestSecurity.User("ana"), Agent("orders", AIToolCallers.Permissions, _manageOrders.Name), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(mayPick);
    }

    [Fact]
    public async Task AnAgentOnItsDefaultRule_IsPickedWithItsOwnPermission()
    {
        // Arrange
        var services = AgentGateTestServices.ForAgents("orders");

        // Act
        var own = await AIAgentPicking.MayPickAsync(services, TestSecurity.User("ana"), Agent("orders"), TestContext.Current.CancellationToken);
        var other = await AIAgentPicking.MayPickAsync(services, TestSecurity.User("ana"), Agent("billing"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(own);
        Assert.False(other);
    }

    [Fact]
    public async Task AccessAnyAIAgent_PicksEveryAgent_AndNobodyPicksNone()
    {
        // Arrange
        var services = AgentGateTestServices.Create(new FakeAuthorizationService((permission, _) => permission.Name == AIPermissions.AccessAnyAIAgent.Name));
        var agent = Agent("orders", AIToolCallers.Permissions, _manageOrders.Name);

        // Act
        var holder = await AIAgentPicking.MayPickAsync(services, TestSecurity.User("ana"), agent, TestContext.Current.CancellationToken);
        var nobody = await AIAgentPicking.MayPickAsync(services, null, agent, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(holder);
        Assert.False(nobody);
    }

    /// <summary>
    /// Verifies that a chat keeps a ticked agent only when the agent's rule lets its caller in: a visitor who holds no
    /// agent permission keeps an agent open to anyone and loses one on its default rule, a signed-in person who holds the
    /// agent's permission keeps both, and an agent that no longer exists is left out.
    /// </summary>
    [Theory]
    [InlineData(false, new[] { "open" })]
    [InlineData(true, new[] { "open", "staff" })]
    public async Task AChat_KeepsOnlyTheAgentsItsCallerMayUse_ByEachAgentsRule(bool signedInWithThePermission, string[] expected)
    {
        // Arrange
        var agents = new[] { Agent("open", AIToolCallers.Anyone), Agent("staff") };
        var profiles = new Mock<IAIProfileManager>();
        profiles
            .Setup(manager => manager.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken _) => ValueTask.FromResult(agents.FirstOrDefault(agent => agent.Name == name)));
        var services = signedInWithThePermission
            ? AgentGateTestServices.ForUser(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user1")], "Identity.Application")), "staff")
            : AgentGateTestServices.ForAgents();
        var handler = new AIAgentAccessCompletionContextBuilderHandler(
            services,
            profiles.Object,
            NullLogger<AIAgentAccessCompletionContextBuilderHandler>.Instance);
        var context = new AICompletionContext { AgentNames = ["open", "staff", "ghost"] };

        // Act
        await handler.BuiltAsync(new AICompletionContextBuiltContext(new AIProfile(), context));

        // Assert
        Assert.Equal(expected, context.AgentNames);
    }

    private static AIProfile Agent(string name, AIToolCallers? callers = null, params string[] permissions)
    {
        var agent = new AIProfile { ItemId = name + "-id", Name = name, Type = AIProfileType.Agent };

        if (callers is { } value)
        {
            agent.Put(new AIAgentAccessMetadata { Callers = value, Permissions = [.. permissions] });
        }

        return agent;
    }
}
