using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances.DataSources;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.DataSources.Deployments;
using CrestApps.OrchardCore.AI.DataSources.Drivers;
using CrestApps.OrchardCore.AI.DataSources.Endpoints;
using CrestApps.OrchardCore.AI.DataSources.Handlers;
using CrestApps.OrchardCore.AI.DataSources.Jobs;
using CrestApps.OrchardCore.AI.DataSources.Migrations;
using CrestApps.OrchardCore.AI.DataSources.Recipes;
using CrestApps.OrchardCore.AI.DataSources.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Migrations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Indexing;
using OrchardCore.Indexing.Core;
using OrchardCore.Indexing.Models;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.AI.DataSources;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddMigrationSkipLog();
        services.AddCoreAIDataSourceRag()
            .AddCoreAIDataSourceStoresYesSql();

        // After CrestApps.Core's handler, which copies the settings a recipe or the API gives.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AIDataSource>, AIDataSourceSecretsHandler>());

        services.AddTransient<IConfigureOptions<AIDataSourceOptions>, AIDataSourceOptionsConfiguration>();
        services.AddSignalOptionsChangeTokenSource<AIDataSourceOptions>();
        services.AddDataMigration<AIDataSourceIndexMigrations>();
        services.AddDataMigration<DataSourceMetadataMigrations>();
        services.AddScoped<ICatalogEntryHandler<AIDataSource>, ImportedCredentialHandler<AIDataSource>>();
        services.AddDisplayDriver<AIDataSource, AIDataSourceDisplayDriver>();
        services.AddDisplayDriver<AIDataSource, AIDataSourceSearchIndexProfileDisplayDriver>();
        services.AddDisplayDriver<AIDataSource, AIDataSourceExternalFieldsDisplayDriver>();
        services.AddPermissionProvider<AIDataSourcesPermissionProvider>();
        services.AddNavigationProvider<AIDataProviderAdminMenu>();
        services.AddDisplayDriver<AIProfile, AIProfileDataSourceDisplayDriver>();
        services.AddDisplayDriver<AIProfileTemplate, AIProfileTemplateDataSourceDisplayDriver>();
        services.AddDisplayDriver<IndexProfile, DataSourceIndexProfileDisplayDriver>();
        services
            .AddSiteDisplayDriver<AIDataSourceSettingsDisplayDriver>()
            .AddNavigationProvider<AISiteSettingsAdminMenu>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, AIPermissions.ManageAIProfiles);

        services.RemoveAll<IAIDataSourceIndexingQueue>()
            .AddScoped<IAIDataSourceIndexingQueue, OrchardAIDataSourceIndexingQueue>();

        services.RemoveAll<IAIDataSourceIndexingService>()
            .AddScoped<DataSourceIndexingService>()
            .AddScoped<IAIDataSourceIndexingService, OrchardAIDataSourceIndexingServiceAdapter>();
        services.AddAIDataSourceSourceHandler<SearchIndexProfileAIDataSourceSourceHandler>(AIDataSourceSourceTypes.SearchIndexProfile);

        // The API and the recipe step validate through the catalog, so the catalog applies each source's own checks.
        services.AddScoped<ICatalogEntryHandler<AIDataSource>, AIDataSourceSourceValidationHandler>();

        // This source reads an index it did not shape, so it has to ask which field carries the content.
        services.Configure<AIDataSourceFieldMappingOptions>(options => options.Require(AIDataSourceSourceTypes.SearchIndexProfile));

        services.AddJob<DataSourceAlignmentJob>(DataSourceAlignmentJob.Name, DataSourceAlignmentJob.Describe)
            .ReplaceBackgroundTask(DataSourceAlignmentJob.Name, "CrestApps.OrchardCore.AI.DataSources.BackgroundTasks.DataSourceAlignmentBackgroundTask");
        services.AddScoped<IDocumentIndexHandler, AIDataSourceDocumentIndexNotificationHandler>();
        services.AddIndexProfileHandler<DataSourceIndexProfileHandler>();
        services.AddIndexProfileHandler<DataSourceSourceIndexProfileHandler>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddGetDataSourceFieldsEndpoint();
    }
}

/// <summary>
/// Registers services and configuration for the DataSourcesContents feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class DataSourcesContentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentHandler, DataSourceContentHandler>();
    }
}

/// <summary>
/// Registers services and configuration for the DataSourcesRecipes feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class DataSourcesRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<AIDataSourceStep>();
    }
}

/// <summary>
/// Registers services and configuration for the DataSourcesOCDeployment feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DataSourcesOCDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AIDataSourceDeploymentSource, AIDataSourceDeploymentStep, AIDataSourceDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Contributes the data source configuration to the AI completion with config workflow activity.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.AI.Chat.Interactions", OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigDataSourceDisplayDriver>();
    }
}

/// <summary>
/// Registers the data source search tool instance source, which exposes an existing AI data source to the
/// model as a callable vector search function.
/// </summary>
[RequireFeatures(AIConstants.Feature.ToolInstances)]
public sealed class DataSourcesToolInstancesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCrestAppsCore(crestApps => crestApps
            .AddAISuite(ai => ai
                .AddToolInstances(toolInstances => toolInstances
                    .AddDataSourceSearchSource()
                )
            )
        );

        services.AddDisplayDriver<AIToolInstance, DataSourceSearchToolInstanceDisplayDriver>();
    }
}
