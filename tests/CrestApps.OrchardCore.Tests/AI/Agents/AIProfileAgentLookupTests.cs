using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// The AI profile tools find an agent by name whether it is stored or added in code by a feature, so they don't report
/// a ticked feature agent as missing.
/// </summary>
public sealed class AIProfileAgentLookupTests
{
    [Fact]
    public async Task AnAgentAFeatureAdds_IsFoundByName()
    {
        // Arrange
        var featureAgent = new AIProfile { ItemId = "feature-agent-content-agent", Name = "content-agent", Type = AIProfileType.Agent };
        var profileManager = new Mock<IAIProfileManager>();
        profileManager.Setup(manager => manager.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((AIProfile)null);
        profileManager.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync([featureAgent]);

        // Act
        var found = await AIProfileToolSupport.FindProfileOrAgentByNameAsync(profileManager.Object, "Content-Agent", TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(featureAgent, found);
    }

    [Fact]
    public async Task AStoredProfile_IsFoundFirst()
    {
        // Arrange
        var stored = new AIProfile { ItemId = "stored", Name = "content-agent", Type = AIProfileType.Chat };
        var profileManager = new Mock<IAIProfileManager>();
        profileManager.Setup(manager => manager.FindByNameAsync("content-agent", It.IsAny<CancellationToken>())).ReturnsAsync(stored);

        // Act
        var found = await AIProfileToolSupport.FindProfileOrAgentByNameAsync(profileManager.Object, "content-agent", TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(stored, found);
        profileManager.Verify(manager => manager.GetAsync(It.IsAny<AIProfileType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnUnknownName_IsNotFound()
    {
        // Arrange
        var profileManager = new Mock<IAIProfileManager>();
        profileManager.Setup(manager => manager.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((AIProfile)null);
        profileManager.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        // Act
        var found = await AIProfileToolSupport.FindProfileOrAgentByNameAsync(profileManager.Object, "missing-agent", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(found);
    }
}
