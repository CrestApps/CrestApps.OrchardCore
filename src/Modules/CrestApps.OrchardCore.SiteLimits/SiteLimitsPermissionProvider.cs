using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.SiteLimits;

internal sealed class SiteLimitsPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions = [SiteLimitsPermissions.ViewPlanAndUsage];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
