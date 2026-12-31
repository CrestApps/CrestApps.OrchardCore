using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Handlers;
using CrestApps.OrchardCore.AI.Chat.Models;
using CrestApps.OrchardCore.AI.Core.Models;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// A chat profile made from a starting point is on the admin menu, as one made in the editor is, unless its template says
/// otherwise. Before, the starting points left it off, so nobody found the new assistant.
/// </summary>
public sealed class AIProfileMenuTemplateApplicationHandlerTests
{
    [Fact]
    public async Task AChatProfile_IsPutOnTheAdminMenu()
    {
        // Arrange
        var profile = new AIProfile { Type = AIProfileType.Chat };

        // Act
        await ApplyAsync(profile);

        // Assert
        Assert.True(profile.TryGetSettings<AIChatProfileSettings>(out var settings));
        Assert.True(settings.IsOnAdminMenu);
    }

    [Fact]
    public async Task ATemplateThatKeepsItsProfilesOffTheMenu_KeepsItsChoice()
    {
        // Arrange
        var profile = new AIProfile { Type = AIProfileType.Chat };
        profile.AlterSettings<AIChatProfileSettings>(settings => settings.IsOnAdminMenu = false);

        // Act
        await ApplyAsync(profile);

        // Assert
        Assert.True(profile.TryGetSettings<AIChatProfileSettings>(out var settings));
        Assert.False(settings.IsOnAdminMenu);
    }

    [Theory]
    [InlineData(AIProfileType.Agent)]
    [InlineData(AIProfileType.Utility)]
    public async Task AProfileNobodyChatsWith_IsLeftAlone(AIProfileType type)
    {
        // Arrange
        var profile = new AIProfile { Type = type };

        // Act
        await ApplyAsync(profile);

        // Assert
        Assert.False(profile.TryGetSettings<AIChatProfileSettings>(out _));
    }

    [Fact]
    public async Task AProfileTheSiteAlreadyHas_StaysOffTheMenu_WhenARecipeAppliesItsTemplateAgain()
    {
        // Arrange: a starting point stored no menu setting before, so the profile looks like one that never had a choice.
        var profile = new AIProfile { Type = AIProfileType.Chat };

        // Act
        await ApplyAsync(profile, isNew: false);

        // Assert
        Assert.False(profile.TryGetSettings<AIChatProfileSettings>(out _));
    }

    private static Task ApplyAsync(AIProfile profile, bool isNew = true)
        => new AIProfileMenuTemplateApplicationHandler().AppliedAsync(new AIProfileTemplateAppliedContext(profile, new AIProfileTemplate()) { IsNew = isNew });
}
