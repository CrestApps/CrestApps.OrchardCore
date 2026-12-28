using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.A2A;

/// <summary>
/// Represents the a2 a permissions.
/// </summary>
public static class A2APermissions
{
    public static readonly Permission ManageA2AConnections = new("ManageA2AConnections", LocalizationSource.Create("Manage agent-to-agent connections", typeof(A2APermissions)));

    public static readonly Permission AccessA2AHost = new("AccessA2AHost", LocalizationSource.Create("Access the A2A host", typeof(A2APermissions)), isSecurityCritical: true);

    public static readonly Permission ManageA2AHostSettings = new("ManageA2AHostSettings", LocalizationSource.Create("Manage the agents the A2A host exposes", typeof(A2APermissions)), isSecurityCritical: true);
}
