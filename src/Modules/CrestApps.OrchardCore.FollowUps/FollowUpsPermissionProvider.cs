using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.FollowUps;

internal sealed class FollowUpsPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        FollowUpsPermissions.ManageFollowUpSettings,
        FollowUpsPermissions.ManageFollowUps,
        FollowUpsPermissions.ViewFollowUps,
    ];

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
