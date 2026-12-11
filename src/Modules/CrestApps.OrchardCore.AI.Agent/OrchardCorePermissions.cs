using OrchardCore.Contents;
using OrchardCore.Contents.Security;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// These permissions mirror those in Orchard Core but are kept internal to avoid a direct dependency on Orchard Core modules.
/// This class should remain internal and only exists to decouple from module-level dependencies.
/// Once Orchard Core moves its permissions to a core library, this class can be removed in favor of referencing the core package directly.
/// </summary>
internal static class OrchardCorePermissions
{
    /// <summary>
    /// Gets the permission to manage features.
    /// </summary>
    public static readonly Permission ManageFeatures = new("ManageFeatures", LocalizationSource.Create("Manage Features", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the permission to manage tenants.
    /// </summary>
    public static readonly Permission ManageTenants = new("ManageTenants", LocalizationSource.Create("Manage tenants", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the permission to view content types.
    /// </summary>
    public static readonly Permission ViewContentTypes = new("ViewContentTypes", LocalizationSource.Create("View content types.", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the security-critical permission to edit content types.
    /// </summary>
    public static readonly Permission EditContentTypes = new("EditContentTypes", LocalizationSource.Create("Edit content types.", typeof(OrchardCorePermissions)), isSecurityCritical: true);

    /// <summary>
    /// Gets the security-critical permission to manage recipes.
    /// </summary>
    public static readonly Permission ManageRecipes = new("ManageRecipes", LocalizationSource.Create("Manage Recipes", typeof(OrchardCorePermissions)), isSecurityCritical: true);

    /// <summary>
    /// Gets the security-critical permission to manage workflows.
    /// </summary>
    public static readonly Permission ManageWorkflows = new("ManageWorkflows", LocalizationSource.Create("Manage workflows", typeof(OrchardCorePermissions)), isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to manage menus. As in the Menu module, the permission to edit Menu content items implies it.
    /// </summary>
    public static readonly Permission ManageMenu = new(
        "ManageMenu",
        LocalizationSource.Create("Manage menus", typeof(OrchardCorePermissions)),
        [ContentTypePermissionsHelper.CreateDynamicPermissionOf(CommonPermissions.EditContent.Name, "Menu")]);

    /// <summary>
    /// Gets the permission to manage taxonomies. Its name is singular in the Taxonomies module.
    /// </summary>
    public static readonly Permission ManageTaxonomies = new("ManageTaxonomy", LocalizationSource.Create("Manage taxonomies", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the security-critical permission to run SQL queries. Orchard Core declares it in OrchardCore.Queries.Core,
    /// a package this repository does not reference.
    /// </summary>
    public static readonly Permission ManageSqlQueries = new("ManageSqlQueries", LocalizationSource.Create("Manage SQL Queries", typeof(OrchardCorePermissions)), isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to create, change, move and delete secrets. The Secrets module declares it in its module
    /// assembly.
    /// </summary>
    public static readonly Permission ManageSecrets = new("ManageSecrets", LocalizationSource.Create("Manage secrets", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the permission to list secrets, without their values. As in the Secrets module, the permission to manage
    /// secrets implies it.
    /// </summary>
    public static readonly Permission ViewSecrets = new("ViewSecrets", LocalizationSource.Create("View secrets", typeof(OrchardCorePermissions)), [ManageSecrets]);

    /// <summary>
    /// Gets the security-critical permission to see the details of the audit trail events about any user. The Users
    /// module declares it in its module assembly.
    /// </summary>
    public static readonly Permission ViewUserAuditTrailEvents = new(
        "ViewUserAuditTrailEvents",
        LocalizationSource.Create("View Audit Trail events about users", typeof(OrchardCorePermissions)),
        [],
        isSecurityCritical: true);

    /// <summary>
    /// Gets the security-critical permission to see the details of the audit trail events about the caller's own
    /// account. As in the Users module, the permission for the events about any user implies it.
    /// </summary>
    public static readonly Permission ViewOwnUserAuditTrailEvents = new(
        "ViewOwnUserAuditTrailEvents",
        LocalizationSource.Create("View Audit Trail events about own user", typeof(OrchardCorePermissions)),
        [ViewUserAuditTrailEvents],
        isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to arrange the widgets of the admin dashboard. The Admin Dashboard module declares it in its
    /// module assembly.
    /// </summary>
    public static readonly Permission ManageAdminDashboard = new("ManageAdminDashboard", LocalizationSource.Create("Manage the Admin Dashboard", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the permission to see the admin dashboard. As in the Admin Dashboard module, the permission to manage the
    /// dashboard implies it.
    /// </summary>
    public static readonly Permission AccessAdminDashboard = new("AccessAdminDashboard", LocalizationSource.Create("Access the Admin Dashboard", typeof(OrchardCorePermissions)), [ManageAdminDashboard]);

    /// <summary>
    /// Gets the permission to manage the custom admin menus. Orchard Core declares it in
    /// OrchardCore.AdminMenu.Abstractions, a package this repository does not reference.
    /// </summary>
    public static readonly Permission ManageAdminMenu = new("ManageAdminMenu", LocalizationSource.Create("Manage the admin menu", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the permission to apply a theme, which also manages the admin color schemes. Orchard Core declares it in the
    /// OrchardCore.Themes module, a package this repository does not reference.
    /// </summary>
    public static readonly Permission ApplyTheme = new("ApplyTheme", LocalizationSource.Create("Apply a Theme", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the permission to manage the tenant feature profiles. The Tenants module declares it in its module assembly.
    /// </summary>
    public static readonly Permission ManageTenantFeatureProfiles = new("ManageTenantFeatureProfiles", LocalizationSource.Create("Manage tenant feature profiles", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the permission to see, change and run the background tasks. The Background Tasks module declares it in its
    /// module assembly.
    /// </summary>
    public static readonly Permission ManageBackgroundTasks = new("ManageBackgroundTasks", LocalizationSource.Create("Manage background tasks", typeof(OrchardCorePermissions)));

    /// <summary>
    /// Gets the security-critical permission to create, design, publish and delete data pipelines. The Data Pipelines
    /// module declares it in its module assembly; a published pipeline runs with the access of the user who published it.
    /// </summary>
    public static readonly Permission ManageDataPipelines = new("ManageDataPipelines", LocalizationSource.Create("Manage data pipelines", typeof(OrchardCorePermissions)), isSecurityCritical: true);

    /// <summary>
    /// Gets the permission to run published data pipelines and cancel their runs. As in the Data Pipelines module, the
    /// permission to manage data pipelines implies it.
    /// </summary>
    public static readonly Permission RunDataPipelines = new("RunDataPipelines", LocalizationSource.Create("Run data pipelines", typeof(OrchardCorePermissions)), [ManageDataPipelines]);

    /// <summary>
    /// Gets the permission to view data pipelines and their runs. As in the Data Pipelines module, the permissions to
    /// manage and to run data pipelines imply it.
    /// </summary>
    public static readonly Permission ViewDataPipelines = new("ViewDataPipelines", LocalizationSource.Create("View data pipelines and their runs", typeof(OrchardCorePermissions)), [ManageDataPipelines, RunDataPipelines]);

    /// <summary>
    /// Gets the permission to list, revoke and delete the shared links of every module. The Data Pipelines Core feature
    /// declares it in the Data Pipelines module assembly.
    /// </summary>
    public static readonly Permission ManageSharedLinks = new("ManageSharedLinks", LocalizationSource.Create("Manage shared links", typeof(OrchardCorePermissions)));

    /// <summary>
    /// The permission to manage the site's Liquid templates, as the Templates module names it.
    /// </summary>
    public static readonly Permission ManageTemplates = new("ManageTemplates", LocalizationSource.Create("Manage templates", typeof(OrchardCorePermissions)), isSecurityCritical: true);

    /// <summary>
    /// The permission to manage the admin's Liquid templates, as the Templates module names it.
    /// </summary>
    public static readonly Permission ManageAdminTemplates = new("ManageAdminTemplates", LocalizationSource.Create("Manage admin templates", typeof(OrchardCorePermissions)), isSecurityCritical: true);

    /// <summary>
    /// The permission to manage placements, as the Placements module names it.
    /// </summary>
    public static readonly Permission ManagePlacements = new("ManagePlacements", LocalizationSource.Create("Manage placements", typeof(OrchardCorePermissions)));

    /// <summary>
    /// The permission to manage layers and their widgets, as the Layers module names it.
    /// </summary>
    public static readonly Permission ManageLayers = new("ManageLayers", LocalizationSource.Create("Manage layers", typeof(OrchardCorePermissions)));

    // The Custom Settings module declares this template in its module assembly; the permission to manage resource
    // settings implies it, as there.
    private static readonly PermissionTemplate _manageCustomSettings = new(
        "ManageCustomSettings_{0}",
        LocalizationSource.Create("Manage Custom Settings - {0}", typeof(OrchardCorePermissions)),
        new Permission("ManageResourceSettings"));

    /// <summary>
    /// Creates the permission to manage one custom settings type, as the Custom Settings module names it.
    /// </summary>
    /// <param name="settingsType">The technical name of the custom settings content type.</param>
    /// <returns>The permission for that settings type.</returns>
    public static Permission CreateManageCustomSettings(string settingsType)
        => _manageCustomSettings.CreateDynamicPermission(settingsType);

    // The Users module declares this template in its module assembly. As there, the permission to manage users implies it.
    private static readonly PermissionTemplate _manageOwnCustomUserSettings = new(
        "ManageOwnCustomUserSettings_{0}",
        LocalizationSource.Create("Manage Own Custom User Settings - {0}", typeof(OrchardCorePermissions)),
        UsersPermissions.ManageUsers);

    /// <summary>
    /// Creates the permission to edit the values of one custom user settings type. Despite its name, the user editor
    /// checks it for whichever user is edited.
    /// </summary>
    /// <param name="settingsType">The technical name of the custom user settings content type.</param>
    /// <returns>The permission for that settings type.</returns>
    public static Permission CreateManageOwnCustomUserSettings(string settingsType)
        => _manageOwnCustomUserSettings.CreateDynamicPermission(settingsType);
}
