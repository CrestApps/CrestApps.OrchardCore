using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The agents that features add in code are not stored, so the profile manager's lookup by name doesn't find them. A
/// check that used only that lookup took them for deleted agents and left them out of chats.
/// </summary>
public sealed class AIProfileOrAgentLookupTests
{
    [Theory]
    [InlineData("support", "stored")]
    [InlineData("Research-Agent", "code")]
    [InlineData(" research-agent ", "code")]
    [InlineData("gone", null)]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public async Task FindsAStoredProfile_ThenAnAgentAddedInCode(string name, string expectedId)
    {
        // Arrange
        var manager = new Mock<IAIProfileManager>();
        manager
            .Setup(m => m.FindByNameAsync("support", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIProfile { ItemId = "stored", Name = "support" });
        manager
            .Setup(m => m.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AIProfile { ItemId = "code", Name = "research-agent", Type = AIProfileType.Agent }]);

        // Act
        var profile = await manager.Object.FindProfileOrAgentByNameAsync(name, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expectedId, profile?.ItemId);
    }
}
