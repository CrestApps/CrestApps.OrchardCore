using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.DataConnectors;

/// <summary>
/// The permission every integration connector (RMM, accounting sync) shares: manage its connections and mappings and
/// see what it brought in. It sits next to the data connections integrations keep their credentials in.
/// </summary>
public static class IntegrationPermissions
{
    /// <summary>
    /// Manage integration connections, their mappings and their logs.
    /// </summary>
    public static readonly Permission ManageIntegrations = new(
        "ManageIntegrations",
        LocalizationSource.Create("Manage integrations, their mappings and their logs", typeof(IntegrationPermissions)),
        isSecurityCritical: true);
}
