using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.DncRegistry.Deployments;
using CrestApps.OrchardCore.DncRegistry.Drivers;
using CrestApps.OrchardCore.DncRegistry.Indexes;
using CrestApps.OrchardCore.DncRegistry.Jobs;
using CrestApps.OrchardCore.DncRegistry.Migrations;
using CrestApps.OrchardCore.DncRegistry.Models;
using CrestApps.OrchardCore.DncRegistry.Recipes;
using CrestApps.OrchardCore.DncRegistry.Reports.DataSources;
using CrestApps.OrchardCore.DncRegistry.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.FileStorage.FileSystem;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.DncRegistry;

/// <summary>
/// Registers core DNC Registry services and settings infrastructure.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteDisplayDriver<DncRegistrySettingsDisplayDriver>();
        services.AddSiteSettingsPermission(DncRegistryConstants.SettingsGroupIds.ImportContentSettings, DncRegistryPermissions.ManageDncRegistrySettings);
        services.AddNavigationProvider<DncRegistryAdminMenu>();
        services.AddPermissionProvider<DncRegistryPermissionProvider>();
    }
}

/// <summary>
/// Registers the USA FTC Do Not Call Registry integration.
/// </summary>
[Feature(DncRegistryConstants.Features.UsaFtc)]
public sealed class UsaFtcStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddHttpClient(nameof(UsaFtcDncRegistry));
        services.AddScoped<INationalDoNotCallRegistry, UsaFtcDncRegistry>();
        services.AddSiteDisplayDriver<UsaFtcDncRegistrySettingsDisplayDriver>();
        services.AddSiteSettingsPermission(DncRegistryConstants.SettingsGroupIds.UsaFtcRegistry, DncRegistryPermissions.ManageDncRegistrySettings);
        services.AddNavigationProvider<UsaFtcDncRegistryAdminMenu>();
    }
}

/// <summary>
/// Registers the Canada LNNTE-DNCL Registry integration.
/// </summary>
[Feature(DncRegistryConstants.Features.CanadaDncl)]
public sealed class CanadaDnclStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddHttpClient(nameof(CanadaDnclRegistry));
        services.AddScoped<INationalDoNotCallRegistry, CanadaDnclRegistry>();
        services.AddSiteDisplayDriver<CanadaDnclRegistrySettingsDisplayDriver>();
        services.AddSiteSettingsPermission(DncRegistryConstants.SettingsGroupIds.CanadaDnclRegistry, DncRegistryPermissions.ManageDncRegistrySettings);
        services.AddNavigationProvider<CanadaDnclRegistryAdminMenu>();
    }
}

/// <summary>
/// Registers the Local DNC Registry feature including storage, indexing, and admin UI.
/// </summary>
[Feature(DncRegistryConstants.Features.Local)]
public sealed class LocalDncRegistryStartup : StartupBase
{
    private readonly IShellConfiguration _configuration;

    public LocalDncRegistryStartup(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<BackgroundWorkPacingOptions>(_configuration.GetSection(BackgroundWorkPacingOptions.SectionName));
        services.Configure<StoreCollectionOptions>(o => o.Collections.Add(DncRegistryConstants.CollectionName));

        services.AddSingleton<ILocalDncFileStore>(serviceProvider =>
        {
            var shellOptions = serviceProvider.GetRequiredService<IOptions<ShellOptions>>().Value;
            var shellSettings = serviceProvider.GetRequiredService<ShellSettings>();
            var logger = serviceProvider.GetRequiredService<ILogger<FileSystemStore>>();
            var path = Path.Combine(shellOptions.ShellsApplicationDataPath, shellOptions.ShellsContainerName, shellSettings.Name, "DncRegistry");
            var fileStore = new FileSystemStore(path, logger);

            return new LocalDncFileStore(fileStore);
        });

        services.Configure<StoreCollectionOptions>(options =>
        {
            options.Collections.Add(DncRegistryConstants.CollectionName);
        });

        services.AddScoped<INationalDoNotCallRegistry, LocalDncRegistry>();
        services.AddConsentSource<DoNotCallListConsentSource>();
        services.AddScoped<ILocalDncListManager, DefaultLocalDncListManager>();
        services.AddJob<LocalDncImportJob>(LocalDncImportJob.Name, LocalDncImportJob.Describe)
            .ReplaceBackgroundTask(LocalDncImportJob.Name, "CrestApps.OrchardCore.DncRegistry.BackgroundTasks.LocalDncImportBackgroundTask");
        services.AddJob<LocalDncListJob>(LocalDncListJob.Name, LocalDncListJob.Describe);
        services.AddNavigationProvider<LocalDncRegistryAdminMenu>();
        services.AddDataMigration<LocalDncRegistryMigrations>();
        services.AddSingleton<IIndexProvider, LocalDncListIndexProvider>();
        services.AddSingleton<IIndexProvider, LocalDncEntryIndexProvider>();
        services.AddScoped<IDisplayDriver<LocalDncList>, LocalDncListDisplayDriver>();
        services.AddScoped<IDisplayDriver<LocalDncListOptions>, LocalDncListOptionsDisplayDriver>();
        services.AddScoped<IDisplayDriver<ImportLocalDncList>, ImportLocalDncListDisplayDriver>();

        // Local lists travel between sites with their numbers, which are queued through the same import as an upload.
        services.AddRecipeExecutionStep<LocalDncListsStep>();
        services.AddScoped<IRecipeStep, LocalDncListsRecipeStepSchema>();
        services.AddDeployment<LocalDncListsDeploymentSource, LocalDncListsDeploymentStep, SummaryDeploymentStepDisplayDriver<LocalDncListsDeploymentStep>>();
        services.AddDeploymentStepSchema<LocalDncListsDeploymentStepSchema>();
    }
}

/// <summary>
/// Exposes the local do-not-call lists and their phone numbers as a data source of Orchard Core, for reports and data
/// pipelines. Only the local registry stores records, so the data source is listed only while it is on.
/// </summary>
[Feature(DncRegistryConstants.Features.Local)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class LocalDncDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<DncListsReportDataSet>()
            .AddScoped<DncEntriesReportDataSet>()
            .AddDataSource<DncRegistryReportDataSource>();
    }
}
