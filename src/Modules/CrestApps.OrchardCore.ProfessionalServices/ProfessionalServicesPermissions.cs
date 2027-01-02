using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ProfessionalServices;

/// <summary>
/// The professional services permissions.
/// </summary>
public static class ProfessionalServicesPermissions
{
    /// <summary>
    /// Changes the professional services settings and sees the Get Started checklist.
    /// </summary>
    public static readonly Permission ManageProfessionalServicesSettings = new(
        "ManageProfessionalServicesSettings",
        LocalizationSource.Create("Manage the professional services settings", typeof(ProfessionalServicesPermissions)));
}

/// <summary>
/// Provides the professional services permissions.
/// </summary>
internal sealed class ProfessionalServicesPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ProfessionalServicesPermissions.ManageProfessionalServicesSettings,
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
