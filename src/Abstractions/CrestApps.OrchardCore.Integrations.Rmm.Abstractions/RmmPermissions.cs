using CrestApps.OrchardCore.DataConnectors;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// The permissions of the RMM integration.
/// </summary>
public static class RmmPermissions
{
    /// <summary>
    /// Manage RMM connections and account mappings and see devices and alerts: the shared integrations permission.
    /// </summary>
    public static readonly Permission ManageIntegrations = IntegrationPermissions.ManageIntegrations;
}
