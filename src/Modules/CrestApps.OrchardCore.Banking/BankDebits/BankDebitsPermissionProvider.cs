using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Provides the permissions of bank debits.
/// </summary>
internal sealed class BankDebitsPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        BankDebitsPermissions.ManageBankDebits,
        BankDebitsPermissions.ViewBankDebits,
    ];

    /// <inheritdoc />
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc />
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
