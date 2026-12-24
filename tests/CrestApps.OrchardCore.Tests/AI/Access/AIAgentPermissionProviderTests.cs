using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Covers which agents have a permission of their own on the roles page: exactly the ones the gate asks it for.
/// </summary>
public sealed class AIAgentPermissionProviderTests
{
    /// <summary>
    /// An agent left on the default rule can be granted to a role, a system agent too: it is offered as a tool, and
    /// without a permission of its own only the holders of the permission to use any agent could use it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAgentOnTheDefaultRule_HasItsOwnPermission(bool isSystem)
    {
        var permissions = await GetPermissionNamesAsync(CreateAgent(AIToolCallers.Default, isSystem));

        Assert.Contains(AIPermissions.CreateAIAgentPermission("report-agent").Name, permissions);
    }

    /// <summary>
    /// An agent open to everyone in the chat needs no permission, so the roles page lists none.
    /// </summary>
    [Fact]
    public async Task AnAgentOpenToAnyone_HasNoPermissionOfItsOwn()
    {
        var permissions = await GetPermissionNamesAsync(CreateAgent(AIToolCallers.Anyone, isSystem: true));

        Assert.Equal([AIPermissions.AccessAnyAIAgent.Name], permissions);
    }

    private static async Task<string[]> GetPermissionNamesAsync(AIProfile agent)
    {
        var manager = new Mock<IAIProfileManager>();

        manager
            .Setup(m => m.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync([agent]);

        var permissions = await new AIAgentPermissionProvider(manager.Object, NullLogger<AIAgentPermissionProvider>.Instance).GetPermissionsAsync();

        return [.. permissions.Select(permission => permission.Name)];
    }

    private static AIProfile CreateAgent(AIToolCallers callers, bool isSystem)
    {
        var agent = new AIProfile
        {
            ItemId = "report-agent-id",
            Name = "report-agent",
            DisplayText = "Report agent",
            Type = AIProfileType.Agent,
        };

        agent.Put(new AgentMetadata
        {
            Availability = AgentAvailability.AlwaysAvailable,
            IsSystem = isSystem,
        });

        agent.Put(new AIAgentAccessMetadata
        {
            Callers = callers,
        });

        return agent;
    }
}
