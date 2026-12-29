using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Drivers;
using CrestApps.OrchardCore.AI.Suggestions.Migrations;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Navigation;
using CrestApps.OrchardCore.AI.Suggestions.Portability;
using CrestApps.OrchardCore.AI.Suggestions.Reports;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.AI.Suggestions.Workflows;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Registers AI suggestions: the store, the suggestion service, the list and the suggestion page.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(AISuggestionsConstants.CollectionName));
        services.AddAISuggestionsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AISuggestion>, AISuggestionHandler>());
        services.AddIndexProvider<AISuggestionIndexProvider>()
            .AddIndexNumberReading();
        services.AddDataMigration<AISuggestionsMigrations>();
        services.AddDataMigration<AISuggestionsFeatureDependenciesMigrations>();
        services.AddPermissionProvider<AISuggestionsPermissionsProvider>();
        services.AddDisplayDriver<AISuggestion, AISuggestionDisplayDriver>();
        services.AddNavigationProvider<AISuggestionsAdminMenu>();
    }
}

/// <summary>
/// Imports AI suggestions with a recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<AISuggestionsRecipeStep>();
}

/// <summary>
/// Exports AI suggestions with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<AISuggestionsDeploymentSource, AISuggestionsDeploymentStep, SummaryDeploymentStepDisplayDriver<AISuggestionsDeploymentStep>>();
}

/// <summary>
/// Describes the AI suggestions recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AISuggestionsRecipeStepSchema>();
        services.AddDeploymentStepSchema<AISuggestionsDeploymentStepSchema>();
    }
}

/// <summary>
/// Starts workflows when suggestions are written and decided, and rejects them from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AISuggestionCreatedEvent, AISuggestionEventDisplayDriver<AISuggestionCreatedEvent>>();
        services.AddActivity<AISuggestionAcceptedEvent, AISuggestionEventDisplayDriver<AISuggestionAcceptedEvent>>();
        services.AddActivity<AISuggestionRejectedEvent, AISuggestionEventDisplayDriver<AISuggestionRejectedEvent>>();
        services.AddActivity<AISuggestionAutoAppliedEvent, AISuggestionEventDisplayDriver<AISuggestionAutoAppliedEvent>>();
        services.AddActivity<AISuggestionUndoneEvent, AISuggestionEventDisplayDriver<AISuggestionUndoneEvent>>();
        services.AddActivity<RejectAISuggestionTask, RejectAISuggestionTaskDisplayDriver>();
        services.AddAISuggestionObserver<AISuggestionWorkflowObserver>();
    }
}

/// <summary>
/// Describes the AI suggestion workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AISuggestionCreatedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionAcceptedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionRejectedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionAutoAppliedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionUndoneEventSchema>()
            .AddWorkflowActivitySchema<RejectAISuggestionTaskSchema>();
    }
}

/// <summary>
/// Exposes AI suggestions as the AI Suggestions data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<AISuggestionsReportDataSource>()
            .AddScoped<IAISuggestionsReportDataSet, AISuggestionsDataSet>();
    }
}

/// <summary>
/// Provides the AI Suggestions permissions.
/// </summary>
internal sealed class AISuggestionsPermissionsProvider : IPermissionProvider
{
    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(AISuggestionsPermissions.All);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = AISuggestionsPermissions.All,
            },
        ];
}
