using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Offers the permission this module owns. The others belong to the modules that own what a profile changes.
/// </summary>
internal sealed class ThemeDesignerPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ThemeDesignerPermissions.ManageWidgets,
    ];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
    {
        return
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
    }
}
