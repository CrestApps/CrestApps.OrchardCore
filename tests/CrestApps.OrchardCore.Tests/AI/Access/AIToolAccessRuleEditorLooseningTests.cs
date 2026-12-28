using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// A rule that admits callers by permission (the record's own one when left on the default) is loosened by a
/// permission the stored rule did not admit, because choosing it hands the record to every role that holds it.
/// </summary>
public sealed class AIToolAccessRuleEditorLooseningTests
{
    private static readonly AIToolAccessResource _connection = new(AIToolAccessResourceType.McpConnection, "mcp1", "GitHub");

    private static readonly string _defaultPermission = AIToolAccessPermissions.CreateMcpConnectionPermission("mcp1").Name;

    [Fact]
    public void GetLoosening_SwappingToAnotherPermission_LetsMoreCallersIn()
    {
        // Act
        var loosening = AIToolAccessRuleEditor.GetLoosening(
            Level(AIToolCallers.Permissions, "ManageGitHubIssues"),
            Level(AIToolCallers.Permissions, "AccessAdminPanel"));

        // Assert
        Assert.Equal(AIToolAccessLoosening.Callers, loosening);
    }

    [Fact]
    public void GetLoosening_FromTheDefaultToAnotherPermission_LetsMoreCallersIn()
    {
        // Act
        var loosening = AIToolAccessRuleEditor.GetLoosening(
            Level(AIToolCallers.Default),
            Level(AIToolCallers.Permissions, "AccessAdminPanel"));

        // Assert
        Assert.Equal(AIToolAccessLoosening.Callers, loosening);
    }

    [Fact]
    public void GetLoosening_NarrowingToASubset_IsNotALoosening()
    {
        // Act
        var loosening = AIToolAccessRuleEditor.GetLoosening(
            Level(AIToolCallers.Permissions, "ManageGitHubIssues", "ManageGitHubPulls"),
            Level(AIToolCallers.Permissions, "managegithubissues"));

        // Assert
        Assert.Equal(AIToolAccessLoosening.None, loosening);
    }

    [Fact]
    public void GetLoosening_FromTheDefaultToTheSameDefaultPermission_IsNotALoosening()
    {
        // Act
        var toPermission = AIToolAccessRuleEditor.GetLoosening(
            Level(AIToolCallers.Default),
            Level(AIToolCallers.Permissions, _defaultPermission));
        var backToDefault = AIToolAccessRuleEditor.GetLoosening(
            Level(AIToolCallers.Permissions, _defaultPermission),
            Level(AIToolCallers.Default));

        // Assert
        Assert.Equal(AIToolAccessLoosening.None, toPermission);
        Assert.Equal(AIToolAccessLoosening.None, backToDefault);
    }

    [Fact]
    public void GetLoosening_FromPermissionsBackToTheDefault_LetsTheRecordsOwnPermissionIn()
    {
        // Act
        var loosening = AIToolAccessRuleEditor.GetLoosening(
            Level(AIToolCallers.Permissions, "ManageGitHubIssues"),
            Level(AIToolCallers.Default));

        // Assert
        Assert.Equal(AIToolAccessLoosening.Callers, loosening);
    }

    [Fact]
    public void GetCallerPermissions_APermissionRuleThatNamesNone_FallsBackToTheRecordsOwnPermission()
    {
        // Act
        var names = AIToolAccessRuleEditor.GetCallerPermissions(AIToolCallers.Permissions, [" ", null], _connection);

        // Assert
        Assert.Equal([_defaultPermission], names);
    }

    /// <summary>
    /// Verifies that moving from signed-in users to a permission the Anonymous role holds lets more callers in (every
    /// visitor), though a permission ranks below signed-in users, so an editor without the "any" permission is refused;
    /// a permission visitors don't hold is a narrowing and is saved.
    /// </summary>
    [Theory]
    [InlineData("ViewTestPages", true)]
    [InlineData("ManageTestOrders", false)]
    public async Task ValidateLooseningAsync_FromSignedInUsersToAPermissionVisitorsHold_LetsMoreCallersIn(string permission, bool loosens)
    {
        // Arrange: the editor holds every permission but the "any" permission of MCP connections.
        var editor = AIToolAccessRuleEditorTestFactory.CreateHolding(AIToolAccessRuleEditorTestFactory.ViewPages.Name, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);
        var modelState = new ModelStateDictionary();

        // Act
        var refused = await editor.ValidateLooseningAsync(
            AIToolAccessResourceType.McpConnection,
            Level(AIToolCallers.SignedInUsers),
            Level(AIToolCallers.Permissions, permission),
            modelState,
            "Access");

        // Assert
        Assert.Equal(loosens ? AIToolAccessLoosening.Callers : AIToolAccessLoosening.None, refused);
        Assert.Equal(!loosens, modelState.IsValid);
    }

    /// <summary>
    /// Verifies that a permission the Anonymous role holds is refused on a record that may not be open to anyone, such
    /// as a destructive connection, as anyone is, while it may be chosen on one that anyone may call.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ValidateAsync_APermissionVisitorsHold_IsRefusedWhereAnyoneIsNot(bool anyoneAllowed, bool valid)
    {
        // Arrange
        var editor = AIToolAccessRuleEditorTestFactory.Create("*");
        var model = new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [AIToolAccessRuleEditorTestFactory.ViewPages.Name] };
        var modelState = new ModelStateDictionary();

        // Act
        var result = await editor.ValidateAsync(model, previous: null, anyoneAllowed, modelState, "Access");

        // Assert
        Assert.Equal(valid, result);
        Assert.Equal(valid, modelState.IsValid);
    }

    /// <summary>
    /// Verifies that a permission saved on the record before stays valid when the Anonymous role is granted it later, so
    /// an unrelated edit of the record still saves.
    /// </summary>
    [Fact]
    public async Task ValidateAsync_AStoredPermissionVisitorsWereGrantedLater_StillSaves()
    {
        // Arrange
        var editor = AIToolAccessRuleEditorTestFactory.Create("*");
        var name = AIToolAccessRuleEditorTestFactory.ViewPages.Name;
        var model = new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [name] };
        var previous = new AIToolCallerSettings { Callers = AIToolCallers.Permissions, Permissions = [name] };
        var modelState = new ModelStateDictionary();

        // Act
        var result = await editor.ValidateAsync(model, previous, anyoneAllowed: false, modelState, "Access");

        // Assert
        Assert.True(result);
        Assert.True(modelState.IsValid);
    }

    private static AIToolAccessLevel Level(AIToolCallers callers, params string[] permissions)
        => new(callers, AIToolKind.External, false, AIToolAccessRuleEditor.GetCallerPermissions(callers, permissions, _connection));
}
