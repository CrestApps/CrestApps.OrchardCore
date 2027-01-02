namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// The settings of site backups.
/// </summary>
public class SiteBackupSettingsViewModel
{
    /// <summary>
    /// Gets or sets the hours between two backups of a site.
    /// </summary>
    public int? EveryHours { get; set; }

    /// <summary>
    /// Gets or sets the days every backup is kept.
    /// </summary>
    public int? KeepAllDays { get; set; }

    /// <summary>
    /// Gets or sets the days one backup of each day is kept.
    /// </summary>
    public int? KeepDays { get; set; }

    /// <summary>
    /// Gets or sets the weeks one backup of each week is kept.
    /// </summary>
    public int? KeepWeeks { get; set; }

    /// <summary>
    /// Gets or sets the months one backup of each month is kept.
    /// </summary>
    public int? KeepMonths { get; set; }
}
