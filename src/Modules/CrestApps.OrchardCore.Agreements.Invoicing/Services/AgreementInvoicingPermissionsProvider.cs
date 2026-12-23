using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Provides the agreement billing permissions.
/// </summary>
internal sealed class AgreementInvoicingPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        AgreementInvoicingPermissions.ManageAgreementBillingSettings,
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
