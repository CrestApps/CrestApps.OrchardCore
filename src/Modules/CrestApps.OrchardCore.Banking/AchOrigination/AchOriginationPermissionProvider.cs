using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

internal sealed class AchOriginationPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        AchOriginationPermissions.ManageAchOriginators,
        AchOriginationPermissions.TransmitAchFiles,
        AchOriginationPermissions.DownloadAchFiles,
        AchOriginationPermissions.ManageAchReturns,
        AchOriginationPermissions.ViewAchFiles,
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
