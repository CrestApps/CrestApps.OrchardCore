using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Drivers;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Migrations;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.ViewModels;
using CrestApps.OrchardCore.DncRegistry.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.DncRegistry;

/// <summary>
/// Registers the site's copies of national do-not-call registries, built from files downloaded from them.
/// </summary>
[Feature(DncRegistryConstants.Features.RegistryFiles)]
public sealed class RegistryFilesStartup : StartupBase
{
    private readonly IShellConfiguration _configuration;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryFilesStartup"/> class.
    /// </summary>
    /// <param name="configuration">The site's configuration.</param>
    public RegistryFilesStartup(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<BackgroundWorkPacingOptions>(_configuration.GetSection(BackgroundWorkPacingOptions.SectionName));
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(DncRegistryConstants.CollectionName));

        services.AddDncFileStore();
        services.AddScoped<IRegistryFileManager, DefaultRegistryFileManager>();
        services.AddScoped<RegistryNumberTable>();
        services.AddScoped<INationalDoNotCallRegistry, UsaRegistryFilesRegistry>();
        services.AddScoped<INationalDoNotCallRegistry, CanadaRegistryFilesRegistry>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, RegistryFilesBackgroundTask>());

        services
            .AddDataMigration<RegistryFileMigrations>()
            .AddIndexProvider<RegistryFileIndexProvider>()
            .AddIndexProvider<RegistryCopyIndexProvider>();
        services.AddNavigationProvider<RegistryFilesAdminMenu>();
        services.AddDisplayDriver<RegistryFile, RegistryFileDisplayDriver>();
        services.AddDisplayDriver<RegistryFileUploadViewModel, RegistryFileUploadDisplayDriver>();
    }
}
