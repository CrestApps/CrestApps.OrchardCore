using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// What the page of a site's backups says about its restores.
/// </summary>
public class SiteRestoreStateViewModel
{
    /// <summary>
    /// Gets or sets the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets the restore that waits or is being done, or <see langword="null"/>.
    /// </summary>
    public SiteRestore Open { get; set; }

    /// <summary>
    /// Gets or sets how far that is.
    /// </summary>
    public string Progress { get; set; }

    /// <summary>
    /// Gets or sets the newest restore when it failed, or <see langword="null"/>.
    /// </summary>
    public SiteRestore Failed { get; set; }

    /// <summary>
    /// Gets or sets why it failed.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets what is left to do.
    /// </summary>
    public SiteRestoreTargetState Target { get; set; }

    /// <summary>
    /// Gets or sets whether the payment providers may no longer list everything since the moment.
    /// </summary>
    public bool IsLongAgo { get; set; }

    /// <summary>
    /// Gets or sets whether the site couldn't find out what happened when somebody tried to let it work.
    /// </summary>
    public bool HasCatchUpFailed { get; set; }
}
