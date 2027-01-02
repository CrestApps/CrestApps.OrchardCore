using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Drivers;
using CrestApps.OrchardCore.ResourcePlanning.Endpoints;
using CrestApps.OrchardCore.ResourcePlanning.Migrations;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Navigation;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Workforce;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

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
        services.AddAdminLists();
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
