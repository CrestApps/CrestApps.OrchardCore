using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Admin;
using CrestApps.OrchardCore.AI.Agent.AdminMenus;
using CrestApps.OrchardCore.AI.Agent.Deployment;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.TenantFeatureProfiles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent.SiteAdministration;

/// <summary>
/// The site administration tools check no permission: whoever can chat with the profile may run them, a visitor who is
/// not signed in and a signed-in caller who holds no permission alike.
/// </summary>
public sealed class SiteAdministrationToolCallerTests
{
    public static TheoryData<string> Tools => new()
    {
        ListSiteSettingsGroupsTool.TheName,
        GetSiteSettingsTool.TheName,
        UpdateSiteSettingsTool.TheName,
        FindAdminPageTool.TheName,
        ListAdminMenusTool.TheName,
        SaveAdminMenuTool.TheName,
        ListTenantFeatureProfilesTool.TheName,
        SaveTenantFeatureProfileTool.TheName,
        ListDeploymentPlansTool.TheName,
        SaveDeploymentPlanTool.TheName,
        DeleteDeploymentPlanTool.TheName,
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task UpdateSiteSettings_WhenNobodyIsSignedIn_SavesTheChange()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(UpdateSiteSettingsTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Equal(1, harness.SiteSaves);
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
        => toolName switch
        {
            ListSiteSettingsGroupsTool.TheName => (new ListSiteSettingsGroupsTool(), []),
            GetSiteSettingsTool.TheName => (new GetSiteSettingsTool(), new() { ["groupId"] = SiteAdministrationToolHarness.GroupId }),
            UpdateSiteSettingsTool.TheName => (new UpdateSiteSettingsTool(), new()
            {
                ["groupId"] = SiteAdministrationToolHarness.GroupId,
                ["changes"] = JsonNode.Parse("""{ "ISite.TestSettings": { "ShowBanner": true } }"""),
            }),
            FindAdminPageTool.TheName => (new FindAdminPageTool(), new() { ["search"] = "settings" }),
            ListAdminMenusTool.TheName => (new ListAdminMenusTool(), []),
            SaveAdminMenuTool.TheName => (new SaveAdminMenuTool(), new() { ["name"] = "Reports", ["menuItems"] = new JsonArray() }),
            ListTenantFeatureProfilesTool.TheName => (new ListTenantFeatureProfilesTool(), []),
            SaveTenantFeatureProfileTool.TheName => (new SaveTenantFeatureProfileTool(), new() { ["name"] = "Small", ["rules"] = new JsonArray() }),
            ListDeploymentPlansTool.TheName => (new ListDeploymentPlansTool(), []),
            SaveDeploymentPlanTool.TheName => (new SaveDeploymentPlanTool(), new() { ["name"] = "Plan", ["steps"] = new JsonArray() }),
            DeleteDeploymentPlanTool.TheName => (new DeleteDeploymentPlanTool(), new() { ["id"] = 7 }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
}
