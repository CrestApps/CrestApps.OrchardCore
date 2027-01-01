using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// The permissions of the Orchard Core Tenants module that this solution checks. Permissions are matched by name, and a
/// library can't reference the module that declares them.
/// </summary>
public static class TenantPermissions
{
    /// <summary>
    /// Allows creating, changing, enabling, disabling and removing the tenants of the site.
    /// </summary>
    public static readonly Permission ManageTenants = new("ManageTenants", LocalizationSource.Create("Manage tenants", typeof(TenantPermissions)));
}
