using CrestApps.OrchardCore.Users.Core.Models;
using CrestApps.OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// The user name section of the user editor checks its fields through <see cref="UserFullNameRules"/>. These tests pin
/// what the editor did before the rules moved there: each name the settings require must be given, and the errors come
/// in the order display name, first, last, then middle name.
/// </summary>
public sealed class UserFullNameRulesTests
{
    /// <summary>
    /// Every required name left blank is reported, in the editor's order.
    /// </summary>
    [Fact]
    public void GetMissingRequired_ReportsEachRequiredBlankName_InTheEditorsOrder()
    {
        // Arrange
        var settings = new DisplayNameSettings
        {
            DisplayName = DisplayNamePropertyType.Required,
            FirstName = DisplayNamePropertyType.Required,
            MiddleName = DisplayNamePropertyType.Required,
            LastName = DisplayNamePropertyType.Required,
        };

        // Act
        var missing = UserFullNameRules.GetMissingRequired(settings, " ", null, string.Empty, "  ");

        // Assert
        Assert.Equal(["DisplayName", "FirstName", "LastName", "MiddleName"], missing);
    }

    /// <summary>
    /// Optional and hidden names may be blank, and given names are not reported.
    /// </summary>
    [Fact]
    public void GetMissingRequired_IgnoresOptionalAndGivenNames()
    {
        // Arrange
        var settings = new DisplayNameSettings
        {
            DisplayName = DisplayNamePropertyType.Optional,
            FirstName = DisplayNamePropertyType.Required,
            MiddleName = DisplayNamePropertyType.None,
            LastName = DisplayNamePropertyType.Required,
        };

        // Act
        var missing = UserFullNameRules.GetMissingRequired(settings, null, "Jane", null, null);

        // Assert
        Assert.Equal(["LastName"], missing);
    }

    /// <summary>
    /// Names that are all given pass.
    /// </summary>
    [Fact]
    public void GetMissingRequired_WhenEveryRequiredNameIsGiven_ReportsNothing()
    {
        // Arrange
        var settings = new DisplayNameSettings
        {
            DisplayName = DisplayNamePropertyType.Required,
            FirstName = DisplayNamePropertyType.Required,
            MiddleName = DisplayNamePropertyType.Required,
            LastName = DisplayNamePropertyType.Required,
        };

        // Act
        var missing = UserFullNameRules.GetMissingRequired(settings, "Jane Q. Doe", "Jane", "Quinn", "Doe");

        // Assert
        Assert.Empty(missing);
    }
}
