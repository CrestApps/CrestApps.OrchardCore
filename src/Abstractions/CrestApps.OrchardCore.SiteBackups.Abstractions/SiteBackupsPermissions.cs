using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// Permissions of the Site Backups block.
/// </summary>
public static class SiteBackupsPermissions
{
    /// <summary>
    /// Allows seeing, taking and removing backups of sites, and changing how often they are taken.
    /// </summary>
    public static readonly Permission ManageSiteBackups = new(
        "ManageSiteBackups",
        LocalizationSource.Create("Manage backups of sites", typeof(SiteBackupsPermissions)),
        isSecurityCritical: true);
}
