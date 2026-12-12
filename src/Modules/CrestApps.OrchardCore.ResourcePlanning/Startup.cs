using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Registers resource planning: the work item directory and the permissions.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddResourcePlanningCore();
        services.AddPermissionProvider<ResourcePlanningPermissionsProvider>();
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
