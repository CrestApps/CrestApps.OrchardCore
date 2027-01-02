using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Deployments;
using CrestApps.OrchardCore.ResourcePlanning.Drivers;
using CrestApps.OrchardCore.ResourcePlanning.Endpoints;
using CrestApps.OrchardCore.ResourcePlanning.Migrations;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Navigation;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using CrestApps.OrchardCore.ResourcePlanning.Reports;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.ResourcePlanning.Workflows;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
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
using OrchardCore.Settings;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Registers resource planning: the work item directory, capacity profiles, the capacity service and the capacity
/// inputs of Workforce shifts, Business Hours holidays and calendar absences, the pages and the permissions.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ResourcePlanningConstants.CollectionName));
        services.AddResourcePlanningCore();

        // The rules of capacity profiles and allocations belong to the feature that imports them, so a recipe and the
        // editor check the same set.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<CapacityProfile>, CapacityProfileHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Allocation>, AllocationHandler>());
        services.AddPermissionProvider<ResourcePlanningPermissionsProvider>();
        services.AddIndexProvider<CapacityProfileIndexProvider>();
        services.AddIndexProvider<AllocationIndexProvider>();
        services.AddDataMigration<ResourcePlanningMigrations>();
        services.AddCapacityInputSource<WorkforceShiftCapacitySource>();
        services.AddCapacityInputSource<HolidayCapacitySource>();
        services.AddCapacityInputSource<CalendarAbsenceCapacitySource>();
        services.AddDisplayDriver<CapacityProfile, CapacityProfileDisplayDriver>();
        services.AddDisplayDriver<Allocation, AllocationDisplayDriver>();
        services.AddScoped<ResourcePlanningLabels>();
        services.AddScoped<AllocationEditorState>();
        services.AddScoped<ResourcePlanningBoardService>();
        services.AddSiteDisplayDriver<ResourcePlanningSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ResourcePlanningConstants.SettingsGroupId, ResourcePlanningPermissions.ManageCapacityProfiles);
        services.AddNavigationProvider<ResourcePlanningAdminMenu>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddWorkItemSearchEndpoints();
}

/// <summary>
/// With Workforce Time Off on, approved time off takes people's capacity away, and approving or cancelling it looks again at
/// the person's confirmed allocations.
/// </summary>
[RequireFeatures(WorkforceConstants.Features.TimeOff)]
public sealed class TimeOffStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCapacityInputSource<WorkforceTimeOffCapacitySource>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeOffRequestObserver, TimeOffAllocationObserver>());
    }
}

/// <summary>
/// Imports capacity profiles with a recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<CapacityProfilesRecipeStep>();
        services.AddRecipeExecutionStep<AllocationsRecipeStep>();
    }
}

/// <summary>
/// Exports capacity profiles with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<CapacityProfilesDeploymentSource, CapacityProfilesDeploymentStep, SummaryDeploymentStepDisplayDriver<CapacityProfilesDeploymentStep>>();
        services.AddDeployment<AllocationsDeploymentSource, AllocationsDeploymentStep, SummaryDeploymentStepDisplayDriver<AllocationsDeploymentStep>>();
    }
}

/// <summary>
/// Describes the Resource Planning recipe and deployment steps and settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, CapacityProfilesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, AllocationsRecipeStepSchema>();
        services.AddDeploymentStepSchema<CapacityProfilesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<AllocationsDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, ResourcePlanningSettingsSchema>();
    }
}

/// <summary>
/// Starts workflows when capacity profiles and allocations change, and books, moves, confirms and releases allocations and
/// sets a person's contract from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<CapacityProfileChangedEvent, ResourcePlanningEventDisplayDriver<CapacityProfileChangedEvent>>();
        services.AddActivity<SetCapacityContractTask, ResourcePlanningTaskDisplayDriver<SetCapacityContractTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<CapacityProfile>, CapacityProfileWorkflowHandler>());
        services.AddActivity<AllocationBookedEvent, ResourcePlanningEventDisplayDriver<AllocationBookedEvent>>();
        services.AddActivity<AllocationChangedEvent, ResourcePlanningEventDisplayDriver<AllocationChangedEvent>>();
        services.AddActivity<AllocationReleasedEvent, ResourcePlanningEventDisplayDriver<AllocationReleasedEvent>>();
        services.AddActivity<AllocationDeletedEvent, ResourcePlanningEventDisplayDriver<AllocationDeletedEvent>>();
        services.AddActivity<OverallocationDetectedEvent, ResourcePlanningEventDisplayDriver<OverallocationDetectedEvent>>();
        services.AddActivity<BookAllocationTask, ResourcePlanningTaskDisplayDriver<BookAllocationTask>>();
        services.AddActivity<MoveAllocationTask, ResourcePlanningTaskDisplayDriver<MoveAllocationTask>>();
        services.AddActivity<ConfirmAllocationTask, ResourcePlanningTaskDisplayDriver<ConfirmAllocationTask>>();
        services.AddActivity<ReleaseAllocationTask, ResourcePlanningTaskDisplayDriver<ReleaseAllocationTask>>();
        services.AddResourcePlanningObserver<AllocationWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Allocation>, AllocationWorkflowHandler>());
    }
}

/// <summary>
/// Describes the Resource Planning workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<CapacityProfileChangedEventSchema>()
            .AddWorkflowActivitySchema<SetCapacityContractTaskSchema>()
            .AddWorkflowActivitySchema<AllocationBookedEventSchema>()
            .AddWorkflowActivitySchema<AllocationChangedEventSchema>()
            .AddWorkflowActivitySchema<AllocationReleasedEventSchema>()
            .AddWorkflowActivitySchema<AllocationDeletedEventSchema>()
            .AddWorkflowActivitySchema<OverallocationDetectedEventSchema>()
            .AddWorkflowActivitySchema<BookAllocationTaskSchema>()
            .AddWorkflowActivitySchema<MoveAllocationTaskSchema>()
            .AddWorkflowActivitySchema<ConfirmAllocationTaskSchema>()
            .AddWorkflowActivitySchema<ReleaseAllocationTaskSchema>();
    }
}

/// <summary>
/// Exposes the allocations and people's capacity by day as the Resource Planning data source, for reports and data
/// pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<ResourcePlanningReportDataSource>()
            .AddScoped<IResourcePlanningReportDataSet, AllocationsDataSet>()
            .AddScoped<IResourcePlanningReportDataSet, CapacityDaysDataSet>();
    }
}

/// <summary>
/// Provides the Resource Planning permissions.
/// </summary>
internal sealed class ResourcePlanningPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ResourcePlanningPermissions.ViewResourcePlans,
        ResourcePlanningPermissions.ViewAllResourcePlans,
        ResourcePlanningPermissions.ManageAllocations,
        ResourcePlanningPermissions.OverrideOverallocation,
        ResourcePlanningPermissions.ManageCapacityProfiles,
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
