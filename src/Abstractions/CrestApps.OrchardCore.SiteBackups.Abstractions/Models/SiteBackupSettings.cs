namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// How often the sites of a parent tenant are backed up and how long the backups are kept. A plan's own numbers go first.
/// </summary>
public sealed class SiteBackupSettings
{
    /// <summary>
    /// Gets or sets the hours between two backups of a site. 0 turns the backups that are taken on their own off.
    /// </summary>
    public int EveryHours { get; set; } = 24;

    /// <summary>
    /// Gets or sets the days every backup is kept.
    /// </summary>
    public int KeepAllDays { get; set; } = 2;

    /// <summary>
    /// Gets or sets the days one backup of each day is kept.
    /// </summary>
    public int KeepDays { get; set; } = 14;

    /// <summary>
    /// Gets or sets the weeks one backup of each week is kept.
    /// </summary>
    public int KeepWeeks { get; set; } = 8;

    /// <summary>
    /// Gets or sets the months one backup of each month is kept.
    /// </summary>
    public int KeepMonths { get; set; } = 6;

    /// <summary>
    /// Gets or sets whether a backup of a random site is tried each week.
    /// </summary>
    public bool TryWeekly { get; set; } = true;
}
