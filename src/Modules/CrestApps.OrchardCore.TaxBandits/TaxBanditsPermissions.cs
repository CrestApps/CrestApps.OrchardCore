using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.TaxBandits;

/// <summary>
/// The TaxBandits permissions.
/// </summary>
public static class TaxBanditsPermissions
{
    /// <summary>
    /// Change the keys of the TaxBandits account returns are filed with.
    /// </summary>
    public static readonly Permission ManageTaxBanditsSettings = new("ManageTaxBanditsSettings", LocalizationSource.Create("Manage TaxBandits settings", typeof(TaxBanditsPermissions)), isSecurityCritical: true);
}
