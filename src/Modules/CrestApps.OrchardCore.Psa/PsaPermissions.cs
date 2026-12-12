using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Psa;

/// <summary>
/// The PSA permissions.
/// </summary>
public static class PsaPermissions
{
    /// <summary>
    /// Changes the PSA settings and sees the Get Started checklist.
    /// </summary>
    public static readonly Permission ManagePsaSettings = new(
        "ManagePsaSettings",
        LocalizationSource.Create("Manage the PSA settings", typeof(PsaPermissions)));
}

/// <summary>
/// Provides the PSA permissions.
/// </summary>
internal sealed class PsaPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        PsaPermissions.ManagePsaSettings,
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
