using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Consent.Services;

/// <summary>
/// Gives administrators the permissions of the consent records.
/// </summary>
internal sealed class ConsentPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ConsentPermissions.ManageConsentGrants,
        ConsentPermissions.ViewConsentGrants,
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
        ];
}
