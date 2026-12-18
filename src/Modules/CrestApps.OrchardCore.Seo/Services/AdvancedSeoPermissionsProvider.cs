using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Seo.Services;

/// <summary>
/// Provides the permissions of the Advanced SEO feature.
/// </summary>
public sealed class AdvancedSeoPermissionsProvider : IPermissionProvider
{
    /// <summary>
    /// Lets a user change the advanced SEO settings.
    /// </summary>
    public static readonly Permission ManageAdvancedSeoSettings = new("ManageAdvancedSeoSettings", LocalizationSource.Create<AdvancedSeoPermissionsProvider>("Manage the advanced SEO settings"));

    /// <summary>
    /// Lets a user see the SEO scores and reports of the site's pages.
    /// </summary>
    public static readonly Permission ViewSeoReports = new("ViewSeoReports", LocalizationSource.Create<AdvancedSeoPermissionsProvider>("View the SEO scores and reports of pages"), [ManageAdvancedSeoSettings]);

    /// <summary>
    /// Lets a user audit pages on demand.
    /// </summary>
    public static readonly Permission RunSeoAudits = new("RunSeoAudits", LocalizationSource.Create<AdvancedSeoPermissionsProvider>("Audit pages for SEO on demand"), [ManageAdvancedSeoSettings]);

    /// <summary>
    /// Lets a user ask AI to review a page and suggest SEO improvements.
    /// </summary>
    public static readonly Permission UseSeoAI = new("UseSeoAI", LocalizationSource.Create<AdvancedSeoPermissionsProvider>("Ask AI to review pages and suggest SEO improvements"), [ManageAdvancedSeoSettings]);

    private readonly IEnumerable<Permission> _allPermissions =
    [
        ManageAdvancedSeoSettings,
        ViewSeoReports,
        RunSeoAudits,
        UseSeoAI,
    ];

    /// <summary>
    /// Gets the permissions of the feature.
    /// </summary>
    /// <returns>The permissions.</returns>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <summary>
    /// Gets the roles that hold the permissions by default.
    /// </summary>
    /// <returns>The default stereotypes.</returns>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() =>
    [
        new PermissionStereotype
        {
            Name = OrchardCoreConstants.Roles.Administrator,
            Permissions = _allPermissions,
        },
        new PermissionStereotype
        {
            Name = OrchardCoreConstants.Roles.Editor,
            Permissions =
            [
                ViewSeoReports,
                RunSeoAudits,
                UseSeoAI,
            ],
        },
    ];
}
