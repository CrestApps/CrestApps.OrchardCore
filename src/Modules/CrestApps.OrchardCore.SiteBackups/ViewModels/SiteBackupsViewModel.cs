using OrchardCore.Admin;

namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// The backups of a site.
/// </summary>
public class SiteBackupsViewModel
{
    /// <summary>
    /// Gets or sets the identifier of the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets the name of the site.
    /// </summary>
    public string SiteName { get; set; }

    /// <summary>
    /// Gets or sets what the sites of this tenant are called.
    /// </summary>
    public string SitesLabel { get; set; }

    /// <summary>
    /// Gets or sets why no backup can be taken, in words, or <see langword="null"/>.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets how often it is backed up, in words.
    /// </summary>
    public string Schedule { get; set; }

    /// <summary>
    /// Gets or sets how long backups are kept, in words.
    /// </summary>
    public string Kept { get; set; }

    /// <summary>
    /// Gets or sets whether the plan of the site says so, rather than the settings.
    /// </summary>
    public bool IsFromPlan { get; set; }

    /// <summary>
    /// Gets or sets whether a backup waits or is being taken.
    /// </summary>
    public bool IsOpen { get; set; }

    /// <summary>
    /// Gets or sets what is said about restores.
    /// </summary>
    public SiteRestoreStateViewModel Restore { get; set; }

    /// <summary>
    /// Gets or sets whether the site can be restored to any moment.
    /// </summary>
    public bool HasMoments { get; set; }

    /// <summary>
    /// Gets or sets the backups.
    /// </summary>
    public AdminListContext<SiteBackupRow> List { get; set; }
}
