using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Pins the rules the Categories page moved into <see cref="CalendarCategoryRules"/>: which colors it accepts, who may change
/// or delete a category, and who owns the category it saves.
/// </summary>
public sealed class CalendarCategoryRulesTests
{
    /// <summary>
    /// Only a #rrggbb color is accepted, around spaces, in any case; a blank or short color is refused.
    /// </summary>
    [Theory]
    [InlineData("#2f9e44", true)]
    [InlineData("  #2F9E44 ", true)]
    [InlineData("#2f9e4", false)]
    [InlineData("2f9e44", false)]
    [InlineData("#2f9e44aa", false)]
    [InlineData("red", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsValidColor_AcceptsOnlySixDigitHexColors(string color, bool expected)
    {
        // Arrange

        // Act
        var valid = CalendarCategoryRules.IsValidColor(color);

        // Assert
        Assert.Equal(expected, valid);
    }

    /// <summary>
    /// A shared category can be changed only by someone who may manage shared categories, whoever they are.
    /// </summary>
    [Fact]
    public void CanChange_SharedCategory_NeedsTheRightToManageShared()
    {
        // Arrange
        var category = new CalendarCategory { Name = "Holidays", Color = "#e03131" };

        // Act
        var withRight = CalendarCategoryRules.CanChange(category, "ada", canManageShared: true);
        var withoutRight = CalendarCategoryRules.CanChange(category, "ada", canManageShared: false);

        // Assert
        Assert.True(withRight);
        Assert.False(withoutRight);
    }

    /// <summary>
    /// A personal category can be changed by its owner only; the right to manage shared categories does not open someone
    /// else's.
    /// </summary>
    [Fact]
    public void CanChange_PersonalCategory_OnlyByItsOwner()
    {
        // Arrange
        var category = new CalendarCategory { Name = "Gym", Color = "#1971c2", OwnerId = "ada" };

        // Act
        var owner = CalendarCategoryRules.CanChange(category, "ada", canManageShared: false);
        var otherManager = CalendarCategoryRules.CanChange(category, "grace", canManageShared: true);
        var anonymous = CalendarCategoryRules.CanChange(category, null, canManageShared: true);

        // Assert
        Assert.True(owner);
        Assert.False(otherManager);
        Assert.False(anonymous);
    }

    /// <summary>
    /// A saved category gets the trimmed name and the trimmed color in lower case.
    /// </summary>
    [Fact]
    public void Apply_TrimsTheNameAndLowersTheColor()
    {
        // Arrange
        var category = new CalendarCategory();

        // Act
        CalendarCategoryRules.Apply(category, "  Sales calls ", " #2F9E44 ", shared: false, canShare: false, userId: "ada");

        // Assert
        Assert.Equal("Sales calls", category.Name);
        Assert.Equal("#2f9e44", category.Color);
    }

    /// <summary>
    /// A calendar manager who asks for a shared category saves it without an owner, so everyone sees it.
    /// </summary>
    [Fact]
    public void Apply_ManagerSharing_SavesASharedCategory()
    {
        // Arrange
        var category = new CalendarCategory { OwnerId = "ada" };

        // Act
        CalendarCategoryRules.Apply(category, "Holidays", "#e03131", shared: true, canShare: true, userId: "ada");

        // Assert
        Assert.Null(category.OwnerId);
        Assert.True(category.IsShared);
    }

    /// <summary>
    /// Someone who may not share keeps the category as their own even when the form asks for a shared one, and a manager
    /// who does not ask for sharing owns it too.
    /// </summary>
    [Fact]
    public void Apply_WithoutSharing_TheSaverOwnsTheCategory()
    {
        // Arrange
        var notAllowed = new CalendarCategory();
        var notAsked = new CalendarCategory();

        // Act
        CalendarCategoryRules.Apply(notAllowed, "Mine", "#2f9e44", shared: true, canShare: false, userId: "grace");
        CalendarCategoryRules.Apply(notAsked, "Also mine", "#2f9e44", shared: false, canShare: true, userId: "ada");

        // Assert
        Assert.Equal("grace", notAllowed.OwnerId);
        Assert.Equal("ada", notAsked.OwnerId);
        Assert.False(notAllowed.IsShared);
        Assert.False(notAsked.IsShared);
    }
}
