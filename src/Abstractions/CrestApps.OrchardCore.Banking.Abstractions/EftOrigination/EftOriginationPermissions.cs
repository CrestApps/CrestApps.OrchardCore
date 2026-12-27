using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// The permissions of Canadian direct deposit.
/// </summary>
public static class EftOriginationPermissions
{
    /// <summary>
    /// Add, change and remove EFT originators.
    /// </summary>
    public static readonly Permission ManageEftOriginators = new("ManageEftOriginators", LocalizationSource.Create("Manage EFT originators", typeof(EftOriginationPermissions)));

    /// <summary>
    /// Download a Canadian bank file, which holds the full account number of everyone in it.
    /// </summary>
    public static readonly Permission DownloadEftFiles = new("DownloadEftFiles", LocalizationSource.Create("Download EFT files, which hold full account numbers", typeof(EftOriginationPermissions)), isSecurityCritical: true);
}
