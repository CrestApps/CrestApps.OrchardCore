using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// The ACH Origination permissions.
/// </summary>
public static class AchOriginationPermissions
{
    /// <summary>
    /// Add, change and remove ACH originators, and change the ACH settings.
    /// </summary>
    public static readonly Permission ManageAchOriginators = new("ManageAchOriginators", LocalizationSource.Create("Manage ACH originators and settings", typeof(AchOriginationPermissions)));

    /// <summary>
    /// Record what happened to a bank file: sent to the bank, acknowledged or rejected.
    /// </summary>
    public static readonly Permission TransmitAchFiles = new("TransmitAchFiles", LocalizationSource.Create("Send ACH files and record what the bank did with them", typeof(AchOriginationPermissions)));

    /// <summary>
    /// Download a bank file, which holds the full account number of everyone in it. Every download is written to the
    /// Audit Trail when it is on.
    /// </summary>
    public static readonly Permission DownloadAchFiles = new("DownloadAchFiles", LocalizationSource.Create("Download ACH files, which hold full account numbers", typeof(AchOriginationPermissions)), isSecurityCritical: true);

    /// <summary>
    /// Import the bank's returns and notices of change, and settle those that need a person.
    /// </summary>
    public static readonly Permission ManageAchReturns = new("ManageAchReturns", LocalizationSource.Create("Import and settle ACH returns", typeof(AchOriginationPermissions)));

    /// <summary>
    /// See the bank files, their entries, the returns and the return rates. Account numbers show only their last digits.
    /// </summary>
    public static readonly Permission ViewAchFiles = new("ViewAchFiles", LocalizationSource.Create("View ACH files and returns", typeof(AchOriginationPermissions)), [ManageAchOriginators, TransmitAchFiles, DownloadAchFiles, ManageAchReturns]);
}
