using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Chat.Interactions.Drivers;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat.Interactions;

/// <summary>
/// What the agent checkboxes of a chat interaction save. For a user who may use every agent, the save is what it was
/// before the per-agent permission: only the ticked on-demand agents that have a description. The per-agent permission,
/// which the change meant to add, keeps an agent the user may not use from being ticked, and keeps one ticked earlier as
/// it is.
/// </summary>
public sealed class ChatInteractionAgentsDisplayDriverTests
{
    /// <summary>
    /// A user who may use every agent saves the ticked on-demand agents with a description; an always-available agent,
    /// an agent without a description, an unknown agent and an agent no longer ticked are not saved.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenTheUserMayUseEveryAgent_SavesOnlyTheTickedOnDemandAgents()
    {
        // Arrange
        var interaction = new ChatInteraction { ItemId = "interaction-1", AgentNames = ["writer", "researcher"] };
        var driver = CreateDriver(allowed: ["writer", "researcher", "translator", "always", "silent"]);

        // Act
        await driver.UpdateAsync(interaction, Post(("writer", false), ("translator", true), ("always", true), ("silent", true), ("ghost", true), ("researcher", true)));

        // Assert
        Assert.Equal(["translator", "researcher"], interaction.AgentNames);
    }

    /// <summary>
    /// An agent the user may not use can't be ticked, and one ticked earlier stays saved.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenTheUserMayNotUseAnAgent_NeitherTicksNorDropsIt()
    {
        // Arrange
        var interaction = new ChatInteraction { ItemId = "interaction-1", AgentNames = ["researcher"] };
        var driver = CreateDriver(allowed: ["writer"]);

        // Act
        await driver.UpdateAsync(interaction, Post(("writer", true), ("translator", true)));

        // Assert
        Assert.Equal(["writer", "researcher"], interaction.AgentNames);
    }

    /// <summary>
    /// Clearing every box saves no agent the user may use.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenNothingIsTicked_SavesNoAgent()
    {
        // Arrange
        var interaction = new ChatInteraction { ItemId = "interaction-1", AgentNames = ["writer"] };
        var driver = CreateDriver(allowed: ["writer", "researcher", "translator"]);

        // Act
        await driver.UpdateAsync(interaction, Post());

        // Assert
        Assert.Empty(interaction.AgentNames);
    }

    private static ChatInteractionAgentsDisplayDriver CreateDriver(string[] allowed)
    {
        var profiles = new Mock<IAIProfileManager>();
        profiles
            .Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                Agent("writer", AgentAvailability.OnDemand),
                Agent("researcher", AgentAvailability.OnDemand),
                Agent("translator", AgentAvailability.OnDemand),
                Agent("always", AgentAvailability.AlwaysAvailable),
                Agent("silent", AgentAvailability.OnDemand, description: null),
            ]);

        return new ChatInteractionAgentsDisplayDriver(
            profiles.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana"), RequestServices = AgentGateTestServices.ForAgents(allowed) } },
            Authorization(allowed),
            new PassThroughStringLocalizer<ChatInteractionAgentsDisplayDriver>());
    }

    private static AIProfile Agent(string name, AgentAvailability availability, string description = "An agent.")
    {
        var agent = new AIProfile { ItemId = name + "-id", Name = name, DisplayText = name, Description = description, Type = AIProfileType.Agent };
        agent.Put(new AgentMetadata { Availability = availability });

        return agent;
    }

    private static IAuthorizationService Authorization(string[] allowed)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission == AIPermissions.AccessAIAgent) &&
                resource is string name && allowed.Contains(name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return authorization.Object;
    }

    private static UpdateEditorContext Post(params (string Name, bool Ticked)[] rows)
        => PostedFormUpdateModel.CreateContext(new EditChatInteractionAgentsViewModel
        {
            Agents = [.. rows.Select(row => new ToolEntry { ItemId = row.Name, IsSelected = row.Ticked })],
        });
}
