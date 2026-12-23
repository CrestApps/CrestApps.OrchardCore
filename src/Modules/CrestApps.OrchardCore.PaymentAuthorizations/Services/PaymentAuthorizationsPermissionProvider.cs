using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Gives administrators every permission, and signed-in users the one to manage their own authorizations.
/// </summary>
internal sealed class PaymentAuthorizationsPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        PaymentAuthorizationsPermissions.ManagePaymentAuthorizations,
        PaymentAuthorizationsPermissions.ViewPaymentAuthorizations,
        PaymentAuthorizationsPermissions.ManageOwnPaymentAuthorizations,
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
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Authenticated,
                Permissions = [PaymentAuthorizationsPermissions.ManageOwnPaymentAuthorizations],
            },
        ];
}
