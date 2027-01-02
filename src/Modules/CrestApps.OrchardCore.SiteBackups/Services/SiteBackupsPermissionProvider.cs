using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Offers the permissions of site backups to roles.
/// </summary>
internal sealed class SiteBackupsPermissionProvider : IPermissionProvider
{
    private static readonly Permission[] _permissions = [SiteBackupsPermissions.ManageSiteBackups];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult<IEnumerable<Permission>>(_permissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _permissions,
            },
        ];
}
