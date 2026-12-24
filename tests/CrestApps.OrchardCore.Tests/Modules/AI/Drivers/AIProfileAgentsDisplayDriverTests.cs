using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// What the agent checkboxes on an AI profile's Capabilities tab save. For a user who may use every agent, the save is
/// what it was before the per-agent permission: only the ticked on-demand agents other than the profile itself. The
/// per-agent permission, which the change meant to add, keeps an agent the user may not use from being ticked, and keeps
/// one someone else ticked as it is.
/// </summary>
public sealed class AIProfileAgentsDisplayDriverTests
{
    /// <summary>
    /// A user who may use every agent saves the ticked on-demand agents; an always-available agent, the profile itself,
    /// an unknown agent and an agent no longer ticked are not saved.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenTheUserMayUseEveryAgent_SavesOnlyTheTickedOnDemandAgents()
    {
        // Arrange
        var profile = Profile(saved: ["writer", "researcher"]);
        var driver = CreateDriver(allowed: ["writer", "researcher", "translator", "always", "support"]);

        // Act
        await driver.UpdateAsync(profile, Post(("writer", false), ("translator", true), ("always", true), ("support", true), ("ghost", true), ("researcher", true)));

        // Assert
        Assert.Equal(["translator", "researcher"], profile.GetOrCreate<AgentInvocationMetadata>().Names);
    }

    /// <summary>
    /// An agent the user may not use can't be ticked, even by a forged post.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenTheUserMayNotUseAnAgent_DoesNotSaveItWhenTicked()
    {
        // Arrange
        var profile = Profile(saved: []);
        var driver = CreateDriver(allowed: ["writer"]);

        // Act
        await driver.UpdateAsync(profile, Post(("writer", true), ("researcher", true)));

        // Assert
        Assert.Equal(["writer"], profile.GetOrCreate<AgentInvocationMetadata>().Names);
    }

    /// <summary>
    /// An agent someone else ticked that this user may not use isn't on the form, and stays saved.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenAnotherUserTickedAnAgentThisUserMayNotUse_KeepsIt()
    {
        // Arrange
        var profile = Profile(saved: ["researcher", "writer"]);
        var driver = CreateDriver(allowed: ["writer", "translator"]);

        // Act
        await driver.UpdateAsync(profile, Post(("writer", false), ("translator", true)));

        // Assert
        Assert.Equal(["translator", "researcher"], profile.GetOrCreate<AgentInvocationMetadata>().Names);
    }

    /// <summary>
    /// Each listed agent gives the page the tools it carries, so the tool list can hide them while the agent is ticked;
    /// an agent without tools gives none, and an agent the user may not use isn't listed.
    /// </summary>
    [Fact]
    public async Task EditAsync_GivesEachListedAgentTheToolsItCarries()
    {
        // Arrange
        var profile = Profile(saved: []);
        var driver = CreateDriver(allowed: ["writer", "researcher"]);

        // Act
        var model = (await DisplayResultModels.BuildAsync<EditProfileAgentsViewModel>(await driver.EditAsync(profile, null)))[0];

        // Assert
        Assert.Equal(["createOrUpdateContentItem", "publishContentItem"], model.AgentToolNames["WRITER"]);
        Assert.Empty(model.AgentToolNames["researcher"]);
        Assert.False(model.AgentToolNames.ContainsKey("translator"));
        Assert.Equal(["researcher", "writer"], model.Agents.Select(agent => agent.ItemId));
    }

    private static AIProfile Profile(string[] saved)
    {
        var profile = new AIProfile { ItemId = "support-id", Name = "support", Type = AIProfileType.Agent };
        profile.Put(new AgentInvocationMetadata { Names = saved });

        return profile;
    }

    private static AIProfileAgentsDisplayDriver CreateDriver(string[] allowed)
    {
        var profiles = new Mock<IAIProfileManager>();
        profiles
            .Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                Agent("writer", AgentAvailability.OnDemand, tools: ["createOrUpdateContentItem", "publishContentItem"]),
                Agent("researcher", AgentAvailability.OnDemand),
                Agent("translator", AgentAvailability.OnDemand),
                Agent("always", AgentAvailability.AlwaysAvailable),
                Agent("support", AgentAvailability.OnDemand),
            ]);

        return new AIProfileAgentsDisplayDriver(
            profiles.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana"), RequestServices = AgentGateTestServices.ForAgents(allowed) } },
            Authorization(allowed),
            new PassThroughStringLocalizer<AIProfileAgentsDisplayDriver>());
    }

    private static AIProfile Agent(string name, AgentAvailability availability, string[] tools = null)
    {
        var agent = new AIProfile { ItemId = name + "-id", Name = name, DisplayText = name, Description = "The " + name + " agent.", Type = AIProfileType.Agent };
        agent.Put(new AgentMetadata { Availability = availability });

        if (tools is not null)
        {
            agent.Put(new FunctionInvocationMetadata { Names = tools });
        }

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
        => PostedFormUpdateModel.CreateContext(new EditProfileAgentsViewModel
        {
            Agents = [.. rows.Select(row => new ToolEntry { ItemId = row.Name, IsSelected = row.Ticked })],
        });
}
