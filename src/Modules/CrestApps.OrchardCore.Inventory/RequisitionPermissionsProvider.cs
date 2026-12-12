using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Inventory.Core;
using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// The permissions of purchase requisitions: administrators and warehouse staff manage them, store managers too.
/// </summary>
internal sealed class RequisitionPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ProcurementPermissions.ManageRequisitions,
        ProcurementPermissions.RequestPurchases,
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
            new PermissionStereotype
            {
                Name = CommerceConstants.StaffRoles.StoreManager,
                Permissions = _allPermissions,
            },
            new PermissionStereotype
            {
                Name = CommerceConstants.StaffRoles.Warehouse,
                Permissions = _allPermissions,
            },
        ];
}
