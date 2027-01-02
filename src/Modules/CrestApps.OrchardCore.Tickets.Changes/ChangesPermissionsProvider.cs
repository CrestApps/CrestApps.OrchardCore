using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// The permissions of changes.
/// </summary>
internal sealed class ChangesPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        TicketsChangesPermissions.ManageChanges,
        TicketsChangesPermissions.ApproveChanges,
        TicketsChangesPermissions.ViewChanges,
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
