namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The editor of the ACH rules in Settings › Banking.
/// </summary>
public class AchOriginationSettingsViewModel
{
    /// <summary>
    /// Gets or sets the largest entry that may settle the day it is sent, read with a period in every culture.
    /// </summary>
    public string SameDayEntryLimit { get; set; }

    /// <summary>
    /// Gets or sets how many banking days a notice of change may wait.
    /// </summary>
    public int NoticeWindowDays { get; set; }
}
