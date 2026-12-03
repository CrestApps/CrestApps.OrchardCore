using CrestApps.OrchardCore.Roles.Core;
using CrestApps.OrchardCore.Roles.Core.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Roles;

/// <summary>
/// The Role Picker part's editor saves through <see cref="RolePickerRoleSelection"/>. These tests pin what the editor
/// did before the rules moved there: excluded roles are dropped, a required part needs a role, and a part that allows
/// one role refuses several.
/// </summary>
public sealed class RolePickerRoleSelectionTests
{
    /// <summary>
    /// The roles the settings exclude are dropped and the others keep their order.
    /// </summary>
    [Fact]
    public void Select_DropsTheExcludedRoles_AndKeepsTheOrder()
    {
        // Arrange
        var settings = new RolePickerPartSettings { ExcludedRoles = ["Administrator"] };

        // Act
        var roles = RolePickerRoleSelection.Select(settings, ["Editor", "Administrator", "Author"]);

        // Assert
        Assert.Equal(["Editor", "Author"], roles);
    }

    /// <summary>
    /// No roles picked and no exclusions set give no roles.
    /// </summary>
    [Fact]
    public void Select_WithNothingPickedOrExcluded_GivesNoRoles()
    {
        // Act
        var roles = RolePickerRoleSelection.Select(new RolePickerPartSettings(), null);

        // Assert
        Assert.Empty(roles);
    }

    /// <summary>
    /// A required part with no role kept is refused, with the message for one role or for several.
    /// </summary>
    [Theory]
    [InlineData(false, RolePickerSelectionProblem.RoleRequired)]
    [InlineData(true, RolePickerSelectionProblem.AtLeastOneRoleRequired)]
    public void Check_ARequiredPartWithoutARole_IsRefused(bool allowSelectMultiple, RolePickerSelectionProblem expected)
    {
        // Arrange
        var settings = new RolePickerPartSettings { Required = true, AllowSelectMultiple = allowSelectMultiple };

        // Act
        var problem = RolePickerRoleSelection.Check(settings, []);

        // Assert
        Assert.Equal(expected, problem);
    }

    /// <summary>
    /// A part that allows one role refuses two.
    /// </summary>
    [Fact]
    public void Check_TwoRolesWhereOneIsAllowed_IsRefused()
    {
        // Arrange
        var settings = new RolePickerPartSettings { AllowSelectMultiple = false };

        // Act
        var problem = RolePickerRoleSelection.Check(settings, ["Editor", "Author"]);

        // Assert
        Assert.Equal(RolePickerSelectionProblem.OnlyOneRoleAllowed, problem);
    }

    /// <summary>
    /// Roles that fit the settings, or no role on an optional part, are accepted.
    /// </summary>
    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 1)]
    [InlineData(true, true, 3)]
    [InlineData(false, true, 0)]
    public void Check_RolesThatFitTheSettings_AreAccepted(bool required, bool allowSelectMultiple, int count)
    {
        // Arrange
        var settings = new RolePickerPartSettings { Required = required, AllowSelectMultiple = allowSelectMultiple };
        var roles = Enumerable.Range(1, count).Select(index => "Role" + index).ToArray();

        // Act
        var problem = RolePickerRoleSelection.Check(settings, roles);

        // Assert
        Assert.Equal(RolePickerSelectionProblem.None, problem);
    }
}
