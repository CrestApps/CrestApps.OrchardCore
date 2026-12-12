using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Deployments;
using CrestApps.OrchardCore.ResourcePlanning.Drivers;
using CrestApps.OrchardCore.ResourcePlanning.Migrations;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Navigation;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using CrestApps.OrchardCore.ResourcePlanning.Workflows;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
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
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ResourcePlanningConstants.CollectionName));
        services.AddResourcePlanningCore();
        services.AddPermissionProvider<ResourcePlanningPermissionsProvider>();
        services.AddIndexProvider<CapacityProfileIndexProvider>();
        services.AddDataMigration<ResourcePlanningMigrations>();
        services.AddCapacityInputSource<WorkforceShiftCapacitySource>();
        services.AddCapacityInputSource<HolidayCapacitySource>();
        services.AddCapacityInputSource<CalendarAbsenceCapacitySource>();
        services.AddDisplayDriver<CapacityProfile, CapacityProfileDisplayDriver>();
        services.AddSiteDisplayDriver<ResourcePlanningSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ResourcePlanningConstants.SettingsGroupId, ResourcePlanningPermissions.ManageCapacityProfiles);
        services.AddNavigationProvider<ResourcePlanningAdminMenu>();
    }
}

/// <summary>
/// With Workforce Time Off on, approved time off takes people's capacity away.
/// </summary>
[RequireFeatures(WorkforceConstants.Features.TimeOff)]
public sealed class TimeOffStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCapacityInputSource<WorkforceTimeOffCapacitySource>();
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
    }
}

/// <summary>
/// Describes the Resource Planning recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, CapacityProfilesRecipeStepSchema>();
        services.AddDeploymentStepSchema<CapacityProfilesDeploymentStepSchema>();
    }
}

/// <summary>
/// Starts workflows when capacity profiles change, and sets a person's contract from a task.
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
            .AddWorkflowActivitySchema<SetCapacityContractTaskSchema>();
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
