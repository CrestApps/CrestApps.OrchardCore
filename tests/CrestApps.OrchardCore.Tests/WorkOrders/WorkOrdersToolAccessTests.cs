using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// Who may call the work order settings tools: whoever manages those settings, and for service levels also whoever manages the
/// service level policies.
/// </summary>
public sealed class WorkOrdersToolAccessTests
{
    /// <summary>
    /// The tools of the work order settings.
    /// </summary>
    public static TheoryData<string> SettingTools => new()
    {
        ListWorkOrderSettingsTool.ToolName,
        GetWorkOrderSettingTool.ToolName,
        SaveWorkOrderSettingTool.ToolName,
        DeleteWorkOrderSettingTool.ToolName,
    };

    [Theory]
    [MemberData(nameof(SettingTools))]
    public async Task ASetting_NeedsThePermissionToManageThem(string toolName)
    {
        // Arrange
        using var holder = CreateServices(WorkOrdersPermissions.ManageWorkOrderSettings.Name);
        using var other = CreateServices(WorkOrdersPermissions.ManageWorkOrders.Name, ServiceLevelsPermissions.ManageServiceLevelPolicies.Name);

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(toolName, holder, new() { ["kind"] = "types" });
        var refused = await AIToolAccessTestServices.DecideAsync(toolName, other, new() { ["kind"] = "types" });

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(refused.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(SettingTools))]
    public async Task AServiceLevel_AlsoNeedsThePermissionForServiceLevelPolicies(string toolName)
    {
        // Arrange
        using var settingsOnly = CreateServices(WorkOrdersPermissions.ManageWorkOrderSettings.Name);
        using var both = CreateServices(WorkOrdersPermissions.ManageWorkOrderSettings.Name, ServiceLevelsPermissions.ManageServiceLevelPolicies.Name);

        // Act
        var refused = await AIToolAccessTestServices.DecideAsync(toolName, settingsOnly, new() { ["kind"] = " Service-Levels " });
        var allowed = await AIToolAccessTestServices.DecideAsync(toolName, both, new() { ["kind"] = " Service-Levels " });

        // Assert
        Assert.False(refused.IsAllowed);
        Assert.True(allowed.IsAllowed);
    }

    private static ServiceProvider CreateServices(params string[] permissionNames)
        => AgentToolTestContext.CreateServices(authorize: (permission, _) => permissionNames.Contains(permission.Name)).BuildServiceProvider();
}
