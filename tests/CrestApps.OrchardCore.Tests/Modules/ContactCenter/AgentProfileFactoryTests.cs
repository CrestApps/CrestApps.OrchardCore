using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The agent entitlements page builds a new agent through <see cref="AgentProfileFactory"/>. These tests pin what the
/// page built before the code moved there: the user's id as the name, the user name as the display name, the queues and
/// campaigns picked, the skills from their proficiencies, the memberships tidied, one concurrent interaction, the time
/// it was created, and nothing saved.
/// </summary>
public sealed class AgentProfileFactoryTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    /// <summary>
    /// A new agent holds what the page set on main.
    /// </summary>
    [Fact]
    public async Task NewAsync_BuildsTheAgentThePageBuilt()
    {
        // Arrange
        var manager = Manager();

        // Act
        var agent = await AgentProfileFactory.NewAsync(manager.Object, "user-1", "jane", new AgentManagedConfiguration
        {
            DisplayName = "jane",
            AllowedQueueIds = ["queue-1", "queue-2"],
            AllowedCampaignIds = ["campaign-1"],
            SkillProficiencies = [new AgentSkill { SkillId = " Spanish ", Proficiency = 9 }, new AgentSkill { SkillId = "spanish", Proficiency = 2 }],
            QueueMemberships = [new AgentQueueMembership { QueueId = " queue-1 ", Priority = -1, DelaySeconds = 5 }, new AgentQueueMembership { QueueId = "QUEUE-1", Priority = 3 }],
        }, _now);

        // Assert
        Assert.Equal("user-1", agent.UserId);
        Assert.Equal("jane", agent.UserName);
        Assert.Equal("user-1", agent.Name);
        Assert.Equal("jane", agent.DisplayName);
        Assert.Equal(1, agent.MaxConcurrentInteractions);
        Assert.Equal(["queue-1", "queue-2"], agent.AllowedQueueIds);
        Assert.Equal(["campaign-1"], agent.AllowedCampaignIds);
        Assert.Equal([("Spanish", AgentSkill.MaximumProficiency)], agent.SkillProficiencies.Select(skill => (skill.SkillId, skill.Proficiency)));
        Assert.Equal(["Spanish"], agent.Skills);
        Assert.Equal([("queue-1", 0, 5)], agent.QueueMemberships.Select(membership => (membership.QueueId, membership.Priority, membership.DelaySeconds)));
        Assert.Equal(_now, agent.CreatedUtc);
    }

    /// <summary>
    /// The agent is built only: the page saves it itself.
    /// </summary>
    [Fact]
    public async Task NewAsync_DoesNotSaveTheAgent()
    {
        // Arrange
        var manager = Manager();

        // Act
        await AgentProfileFactory.NewAsync(manager.Object, "user-1", "jane", new AgentManagedConfiguration { DisplayName = "jane" }, _now);

        // Assert
        manager.Verify(value => value.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Once);
        manager.VerifyNoOtherCalls();
    }

    /// <summary>
    /// No queues, campaigns, skills or memberships picked give an agent with none.
    /// </summary>
    [Fact]
    public async Task NewAsync_WithNothingPicked_GivesAnAgentWithNone()
    {
        // Act
        var agent = await AgentProfileFactory.NewAsync(Manager().Object, "user-1", "jane", new AgentManagedConfiguration { DisplayName = "jane" }, _now);

        // Assert
        Assert.Empty(agent.AllowedQueueIds);
        Assert.Empty(agent.AllowedCampaignIds);
        Assert.Empty(agent.Skills);
        Assert.Empty(agent.SkillProficiencies);
        Assert.Empty(agent.QueueMemberships);
    }

    private static Mock<IAgentProfileManager> Manager()
    {
        var manager = new Mock<IAgentProfileManager>();
        manager.Setup(value => value.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns((JsonNode _, CancellationToken _) => ValueTask.FromResult(new AgentProfile { ItemId = "agent-1" }));

        return manager;
    }
}
