using CrestApps.Core;
using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// An agent's "Who may use it" rule is checked the same way on every save path: the profiles API, a restored version
/// and the AI tools apply the rules of the agent's editor. Before, they saved any rule a caller with only "Manage AI
/// profiles" sent, so an agent could be opened to everyone.
/// </summary>
public sealed class AIAgentAccessProfileAccessCheckTests
{
    private static readonly ClaimsPrincipal _caller = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "manager")], "test"));

    [Fact]
    public async Task LettingAnyoneIn_IsRefused_WithoutAccessAnyAIAgent()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create(AIToolAccessRuleEditorTestFactory.ManageOrders.Name));

        // Act
        var errors = await CheckAsync(check, Agent(), Agent(AIToolCallers.Anyone));

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    [Fact]
    public async Task LettingAnyoneIn_IsAllowed_WithAccessAnyAIAgent()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create(AIPermissions.AccessAnyAIAgent.Name));

        // Act
        var errors = await CheckAsync(check, Agent(), Agent(AIToolCallers.Anyone));

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public async Task APermissionTheCallerDoesNotHold_IsRefused_EvenWithAccessAnyAIAgent()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create(AIPermissions.AccessAnyAIAgent.Name));

        // Act
        var errors = await CheckAsync(check, Agent(), Agent(AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageRefunds.Name));

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    /// <summary>
    /// Verifies that a restored version whose rule lets in a permission the saved rule does not is refused, though the
    /// caller holds both permissions: adding a permission hands the agent to every role that holds it.
    /// </summary>
    [Fact]
    public async Task ARestoredRuleThatLetsMoreIn_IsRefused()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.CreateHolding(
            AIToolAccessRuleEditorTestFactory.ManageOrders.Name,
            AIToolAccessRuleEditorTestFactory.ManageRefunds.Name));
        var saved = Agent(AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);
        var restored = Agent(AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name, AIToolAccessRuleEditorTestFactory.ManageRefunds.Name);

        // Act
        var errors = await CheckAsync(check, saved, restored);

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    [Fact]
    public async Task NarrowingTheRule_IsAllowed()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create(AIToolAccessRuleEditorTestFactory.ManageOrders.Name));

        // Act
        var errors = await CheckAsync(check, Agent(AIToolCallers.SignedInUsers), Agent(AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name));

        // Assert
        Assert.Empty(errors);
    }

    /// <summary>
    /// Verifies that a save that leaves the rule alone passes for a caller who holds nothing, so other changes through the
    /// API still save.
    /// </summary>
    [Fact]
    public async Task KeepingTheSavedRule_IsAllowed()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create());

        // Act
        var errors = await CheckAsync(check, Agent(AIToolCallers.Anyone), Agent(AIToolCallers.Anyone));

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public async Task ANewAgentOpenToAnyone_IsRefused_WithoutAccessAnyAIAgent()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create(AIToolAccessRuleEditorTestFactory.ManageOrders.Name));

        // Act
        var errors = await CheckAsync(check, current: null, Agent(AIToolCallers.Anyone));

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    /// <summary>
    /// Verifies that a profile turned into an agent is compared with the default rule, not with a rule stored on it while
    /// it was not an agent.
    /// </summary>
    [Fact]
    public async Task AProfileTurnedIntoAnAgent_IsComparedWithTheDefaultRule()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create(AIToolAccessRuleEditorTestFactory.ManageOrders.Name));
        var chat = Agent(AIToolCallers.Anyone);
        chat.Type = AIProfileType.Chat;

        // Act
        var errors = await CheckAsync(check, chat, Agent(AIToolCallers.Anyone));

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    [Fact]
    public async Task AProfileThatIsNotAnAgent_IsNotChecked()
    {
        // Arrange
        var check = new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create());
        var chat = Agent(AIToolCallers.Anyone);
        chat.Type = AIProfileType.Chat;

        // Act
        var errors = await CheckAsync(check, Agent(), chat);

        // Assert
        Assert.Empty(errors);
    }

    /// <summary>
    /// Verifies that the save paths reach the check through <see cref="AIProfileCapabilityAccess.CheckOwnedCapabilitiesAsync"/>,
    /// which the profiles API, the version restore and the AI tools call.
    /// </summary>
    [Fact]
    public async Task TheSavePaths_ApplyTheCheck_ThroughTheCapabilityChecks()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddSingleton<IAIProfileCapabilityAccessCheck>(new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create()))
            .BuildServiceProvider();
        var errors = new Dictionary<string, string[]>();

        // Act
        await AIProfileCapabilityAccess.CheckOwnedCapabilitiesAsync(services, Agent(), Agent(AIToolCallers.Anyone), _caller, errors, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    private static async Task<Dictionary<string, string[]>> CheckAsync(AIAgentAccessProfileAccessCheck check, AIProfile current, AIProfile changed)
    {
        var errors = new Dictionary<string, string[]>();

        await check.CheckAsync(new AIProfileCapabilityAccessContext(current, changed, _caller, errors), TestContext.Current.CancellationToken);

        return errors;
    }

    private static AIProfile Agent(AIToolCallers? callers = null, params string[] permissions)
    {
        var profile = new AIProfile
        {
            ItemId = "agent1",
            Name = "Support",
            Type = AIProfileType.Agent,
        };

        if (callers is { } value)
        {
            profile.Put(new AIAgentAccessMetadata { Callers = value, Permissions = [.. permissions] });
        }

        return profile;
    }
}
