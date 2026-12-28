using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// An agent's "Who may use it" rule can't be loosened by saving the profile as another type first and as an agent again
/// afterwards, each a save the profiles API accepts.
/// </summary>
public sealed class AIAgentAccessProfileTypeChangeTests
{
    private static readonly ClaimsPrincipal _caller = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "manager")], "test"));

    [Fact]
    public async Task TurningAnAgentIntoAChat_WithALooserRule_IsRefused()
    {
        // Arrange
        var check = CreateCheck(AIToolAccessRuleEditorTestFactory.ManageOrders.Name);
        var agent = Profile(AIProfileType.Agent, AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Act
        var errors = await CheckAsync(check, agent, Profile(AIProfileType.Chat, AIToolCallers.Anyone));

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    [Fact]
    public async Task TurningAnAgentIntoAChat_WithoutItsRule_IsRefused_WhenTheDefaultLetsOthersIn()
    {
        // Arrange
        var check = CreateCheck(AIToolAccessRuleEditorTestFactory.ManageOrders.Name);
        var agent = Profile(AIProfileType.Agent, AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Act
        var errors = await CheckAsync(check, agent, Profile(AIProfileType.Chat));

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    [Fact]
    public async Task TurningAChatWithARuleIntoAnAgent_WithoutTheRule_IsRefused()
    {
        // Arrange
        var check = CreateCheck(AIToolAccessRuleEditorTestFactory.ManageOrders.Name);
        var chat = Profile(AIProfileType.Chat, AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Act
        var errors = await CheckAsync(check, chat, Profile(AIProfileType.Agent));

        // Assert
        Assert.True(errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
    }

    [Fact]
    public async Task TurningAnAgentIntoAChat_WithTheSameRule_IsAllowed()
    {
        // Arrange
        var check = CreateCheck();

        // Act
        var errors = await CheckAsync(
            check,
            Profile(AIProfileType.Agent, AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name),
            Profile(AIProfileType.Chat, AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name));

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public async Task TurningAnAgentIntoAChat_WithALooserRule_IsAllowed_WithAccessAnyAIAgent()
    {
        // Arrange
        var check = CreateCheck(AIPermissions.AccessAnyAIAgent.Name);
        var agent = Profile(AIProfileType.Agent, AIToolCallers.Permissions, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Act
        var errors = await CheckAsync(check, agent, Profile(AIProfileType.Chat, AIToolCallers.Anyone));

        // Assert
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(AIProfileType.Chat)]
    [InlineData(AIProfileType.Agent)]
    public async Task AProfileWithoutARule_SavesFreely(AIProfileType changedType)
    {
        // Arrange
        var check = CreateCheck();

        // Act
        var changed = await CheckAsync(check, Profile(AIProfileType.Chat), Profile(changedType));
        var created = await CheckAsync(check, current: null, Profile(changedType));

        // Assert
        Assert.Empty(changed);
        Assert.Empty(created);
    }

    private static AIAgentAccessProfileAccessCheck CreateCheck(params string[] held)
        => new(AIToolAccessRuleEditorTestFactory.CreateHolding(held));

    private static async Task<Dictionary<string, string[]>> CheckAsync(AIAgentAccessProfileAccessCheck check, AIProfile current, AIProfile changed)
    {
        var errors = new Dictionary<string, string[]>();

        await check.CheckAsync(new AIProfileCapabilityAccessContext(current, changed, _caller, errors), TestContext.Current.CancellationToken);

        return errors;
    }

    private static AIProfile Profile(AIProfileType type, AIToolCallers? callers = null, params string[] permissions)
    {
        var profile = new AIProfile
        {
            ItemId = "profile1",
            Name = "Support",
            Type = type,
        };

        if (callers is { } value)
        {
            profile.Put(new AIAgentAccessMetadata { Callers = value, Permissions = [.. permissions] });
        }

        return profile;
    }
}
