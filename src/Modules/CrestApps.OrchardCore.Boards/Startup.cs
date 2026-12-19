using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Core.Handlers;
using CrestApps.OrchardCore.Boards.Core.Indexes;
using CrestApps.OrchardCore.Boards.Deployments;
using CrestApps.OrchardCore.Boards.Drivers;
using CrestApps.OrchardCore.Boards.Migrations;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Recipes;
using CrestApps.OrchardCore.Boards.Reports;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Boards.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Recipes;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// Boards: their store, rules, pages, pins and permissions. The modules that own records add the board sources.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(BoardsConstants.CollectionName));
        services.AddBoardsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Board>, BoardHandler>());
        services.AddPermissionProvider<BoardsPermissionsProvider>();
        services.AddIndexProvider<BoardIndexProvider>();
        services.AddDataMigration<BoardsMigrations>();
        services.AddDisplayDriver<Board, BoardDisplayDriver>();
        services.TryAddScoped<IBoardPins, UserBoardPins>();
        services.AddTransient<IConfigureOptions<ResourceManagementOptions>, BoardsResourceConfiguration>();
    }
}

/// <summary>
/// Imports boards with the <c>Boards</c> recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<BoardsRecipeStep>();
}

/// <summary>
/// Exports boards with the Boards deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<BoardsDeploymentSource, BoardsDeploymentStep, BoardsDeploymentStepDisplayDriver>();
}

/// <summary>
/// Describes the Boards recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, BoardsRecipeStepSchema>();
        services.AddDeploymentStepSchema<BoardsDeploymentStepSchema>();
    }
}

/// <summary>
/// The Boards workflow events (a board created, changed or deleted, a card moved) and the Move Board Card task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<BoardCreatedEvent, BoardEventActivityDisplayDriver<BoardCreatedEvent>>();
        services.AddActivity<BoardUpdatedEvent, BoardEventActivityDisplayDriver<BoardUpdatedEvent>>();
        services.AddActivity<BoardDeletedEvent, BoardEventActivityDisplayDriver<BoardDeletedEvent>>();
        services.AddActivity<BoardCardMovedEvent, BoardEventActivityDisplayDriver<BoardCardMovedEvent>>();
        services.AddActivity<MoveBoardCardTask, MoveBoardCardTaskDisplayDriver>();
        services.TryAddScoped<BoardsWorkflowTrigger>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Board>, BoardsWorkflowTrigger>(provider => provider.GetRequiredService<BoardsWorkflowTrigger>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBoardObserver, BoardsWorkflowTrigger>(provider => provider.GetRequiredService<BoardsWorkflowTrigger>()));
    }
}

/// <summary>
/// Describes the Boards workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<BoardCreatedEventSchema>()
            .AddWorkflowActivitySchema<BoardUpdatedEventSchema>()
            .AddWorkflowActivitySchema<BoardDeletedEventSchema>()
            .AddWorkflowActivitySchema<BoardCardMovedEventSchema>()
            .AddWorkflowActivitySchema<MoveBoardCardTaskSchema>();
}

/// <summary>
/// Adds the Boards data source.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataSource<BoardsDataSource>();
        services.AddScoped<IBoardsDataSet, BoardsDataSet>();
    }
}

/// <summary>
/// Provides the board permissions.
/// </summary>
internal sealed class BoardsPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        BoardsPermissions.ManageBoards,
        BoardsPermissions.ManageOwnBoards,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
