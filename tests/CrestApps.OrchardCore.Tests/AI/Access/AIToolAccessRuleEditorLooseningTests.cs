using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;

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

    private static AIToolAccessLevel Level(AIToolCallers callers, params string[] permissions)
        => new(callers, AIToolKind.External, false, AIToolAccessRuleEditor.GetCallerPermissions(callers, permissions, _connection));
}
