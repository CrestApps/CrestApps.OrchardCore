using CrestApps.OrchardCore.SiteBackups.Core;
using CrestApps.OrchardCore.SiteBackups.Drivers;
using CrestApps.OrchardCore.SiteBackups.Migrations;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Navigation;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.SiteBackups.ViewModels;
using CrestApps.OrchardCore.TenantHierarchy.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// Registers the backups of child tenants, their page and their settings.
/// </summary>
[Feature(SiteBackupsConstants.Feature)]
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The configuration of the host and the tenant.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<SiteBackupsOptions>(_shellConfiguration.GetSection(SiteBackupsConstants.ConfigurationSection));
        services.AddSiteBackupsCoreServices();
        services.AddScoped<ISiteBackupSubjects, ChildTenantBackupSubjects>();
        services.AddScoped<ISiteRestoreTarget, ChildTenantRestoreTarget>();
        services.AddScoped<ChildTenantBackupConsole>();
        services.AddScoped<SiteBackupText>();
        services.AddScoped<SiteRestorePages>();
        services.AddScoped<SiteRestoreAudit>();
        services.AddDataMigration<SiteBackupsMigrations>();
        services.AddSingleton<IBackgroundTask, SiteBackupsBackgroundTask>();
        services.AddPermissionProvider<SiteBackupsPermissionProvider>();
        services.AddNavigationProvider<SiteBackupsAdminMenu>();
        services.AddSiteDisplayDriver<SiteBackupSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(SiteBackupSettingsDisplayDriver.GroupId, SiteBackupsPermissions.ManageSiteBackups);
        services.AddDisplayDriver<SiteBackupRow, SiteBackupRowDisplayDriver>();
        services.AddDisplayDriver<ChildTenantListItem, ChildTenantBackupDisplayDriver>();
        services.AddTransient<IConfigureOptions<ResourceManagementOptions>, SiteBackupsResourceConfiguration>();
    }
}
