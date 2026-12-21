using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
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
/// What the agent checkboxes on an AI profile template's Capabilities tab save. For a user who may use every agent, the
/// save is what it was before the per-agent permission: only the ticked on-demand agents. The per-agent permission,
/// which the change meant to add, keeps an agent the user may not use from being ticked, and keeps one someone else
/// ticked as it is. A template that doesn't build a profile has no agents to save.
/// </summary>
public sealed class AIProfileTemplateAgentsDisplayDriverTests
{
    /// <summary>
    /// A user who may use every agent saves the ticked on-demand agents; an always-available agent, an unknown agent
    /// and an agent no longer ticked are not saved.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenTheUserMayUseEveryAgent_SavesOnlyTheTickedOnDemandAgents()
    {
        // Arrange
        var template = Template(AITemplateSources.Profile, saved: ["writer", "researcher"]);
        var driver = CreateDriver(allowed: ["writer", "researcher", "translator", "always"]);

        // Act
        await driver.UpdateAsync(template, Post(("writer", false), ("translator", true), ("always", true), ("ghost", true), ("researcher", true)));

        // Assert
        Assert.Equal(["translator", "researcher"], template.GetOrCreate<ProfileTemplateMetadata>().AgentNames);
    }

    /// <summary>
    /// An agent the user may not use can't be ticked, and one someone else ticked stays saved.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenTheUserMayNotUseAnAgent_NeitherTicksNorDropsIt()
    {
        // Arrange
        var template = Template(AITemplateSources.Profile, saved: ["researcher"]);
        var driver = CreateDriver(allowed: ["writer"]);

        // Act
        await driver.UpdateAsync(template, Post(("writer", true), ("translator", true)));

        // Assert
        Assert.Equal(["writer", "researcher"], template.GetOrCreate<ProfileTemplateMetadata>().AgentNames);
    }

    /// <summary>
    /// A template that doesn't build a profile saves no agents.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_WhenTheTemplateIsNotAProfileTemplate_SavesNothing()
    {
        // Arrange
        var template = Template("SystemPrompt", saved: ["researcher"]);
        var driver = CreateDriver(allowed: ["writer", "researcher"]);

        // Act
        var result = await driver.UpdateAsync(template, Post(("writer", true)));

        // Assert
        Assert.Null(result);
        Assert.Equal(["researcher"], template.GetOrCreate<ProfileTemplateMetadata>().AgentNames);
    }

    private static AIProfileTemplate Template(string source, string[] saved)
    {
        var template = new AIProfileTemplate { ItemId = "template-1", Name = "starter", Source = source };
        template.Put(new ProfileTemplateMetadata { AgentNames = saved });

        return template;
    }

    private static AIProfileTemplateAgentsDisplayDriver CreateDriver(string[] allowed)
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
            ]);

        return new AIProfileTemplateAgentsDisplayDriver(
            profiles.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana"), RequestServices = AgentGateTestServices.ForAgents(allowed) } },
            Authorization(allowed),
            new PassThroughStringLocalizer<AIProfileTemplateAgentsDisplayDriver>());
    }

    private static AIProfile Agent(string name, AgentAvailability availability)
    {
        var agent = new AIProfile { ItemId = name + "-id", Name = name, DisplayText = name, Type = AIProfileType.Agent };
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
        => PostedFormUpdateModel.CreateContext(new EditProfileAgentsViewModel
        {
            Agents = [.. rows.Select(row => new ToolEntry { ItemId = row.Name, IsSelected = row.Ticked })],
        });
}
