using CrestApps.Core.AI.Documents.Endpoints;
using CrestApps.Core.AI.FileSources;
using CrestApps.Core.AI.Ingestion;
using CrestApps.Core.AI.FileSources.Connectors;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.FileSources.BackgroundTasks;
using CrestApps.OrchardCore.AI.FileSources.Deployments;
using CrestApps.OrchardCore.AI.FileSources.Drivers;
using CrestApps.OrchardCore.AI.FileSources.Handlers;
using CrestApps.OrchardCore.AI.FileSources.Migrations;
using CrestApps.OrchardCore.AI.FileSources.Recipes;
using CrestApps.OrchardCore.AI.FileSources.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.FileSources;

/// <summary>
/// Registers services and configuration for the File Sources feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Ahead of the file source handler of CrestApps.Core, which merges the data onto the record as it is. The
        // connector features, such as FTP and SFTP, describe their credentials once, with the purpose each is read back with.
        services.AddImportedSecretProtection<FileSource>();
        services.AddOptions<ImportedSecretOptions<FileSource>>()
            .Configure<IOptions<IngestionSourceSecretOptions>>((options, descriptions) =>
            {
                foreach (var credentials in descriptions.Value.Metadata.Values)
                {
                    options.DataProtectionPurposes[credentials.MetadataName] = credentials.DataProtectionPurpose;
                }
            });

        // Registers the File AI data source handler, the connector resolver, the run service, the scheduler
        // and the knowledge ingestion the connectors feed. Nothing here grants access to a folder on its own.
        services.AddCoreFileSources()
            .AddCoreFileSystemConnector()
            .AddCoreFileSourceStoresYesSql();

        // The one folder this tenant may read. It is computed from the tenant's own shell settings and
        // never from configuration or a request, so a tenant administrator cannot widen their own reach.
        //
        // Singleton, not scoped: the folder is a pure function of the tenant's identity and never changes
        // for the life of the shell, and the options it feeds are themselves a singleton. A scoped
        // registration here is a captive dependency, which the container refuses to build at all.
        services.AddSingleton<ITenantFileSourceRoot, TenantFileSourceRoot>();

        services.AddTransient<IConfigureOptions<FileSourceOptions>, FileSourceOptionsConfiguration>();

        // Post-configure, not configure: the framework's own configuration step adds whatever the host set
        // and points the base path at the content root. This has to run after it to take both back, and a
        // single surviving entry is the whole tenant boundary gone.
        services.AddTransient<IPostConfigureOptions<FileSystemConnectorOptions>, FileSystemConnectorOptionsConfiguration>();

        services.AddDataMigration<FileSourceIndexMigrations>();
        services.AddScoped<ICatalogEntryHandler<FileSource>, ImportedCredentialHandler<FileSource>>();

        services.AddDisplayDriver<FileSource, FileSourceDisplayDriver>();
        services.AddDisplayDriver<FileSource, FileSystemFileSourceDisplayDriver>();
        services.AddDisplayDriver<AIDataSource, FileAIDataSourceDisplayDriver>();

        services.AddScoped<IAuthorizationHandler, OrchardKnowledgeFigureAuthorizationHandler>();

        services.AddPermissionProvider<FileSourcePermissionProvider>();
        services.AddNavigationProvider<FileSourceAdminMenu>();

        services.AddSingleton<IBackgroundTask, FileSourceRunBackgroundTask>();

        // File sources travel between sites without their passwords and keys.
        services.AddRecipeExecutionStep<FileSourcesStep>();
        services.AddScoped<IRecipeStep, FileSourcesRecipeStepSchema>();
        services.AddDeployment<FileSourcesDeploymentSource, FileSourcesDeploymentStep, SummaryDeploymentStepDisplayDriver<FileSourcesDeploymentStep>>();
        services.AddDeploymentStepSchema<FileSourcesDeploymentStepSchema>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // An answer citing a figure or a chart from an ingested file links here. Mapped by this feature
        // because it is this feature that registers the knowledge store the endpoint reads.
        routes.AddDownloadKnowledgeFigureEndpoint();
    }
}
