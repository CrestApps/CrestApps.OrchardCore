using CrestApps.OrchardCore.SiteBackups.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// The page that asks whether a site is restored.
/// </summary>
public class SiteRestoreViewModel
{
    /// <summary>
    /// Gets or sets the backup.
    /// </summary>
    public string BackupId { get; set; }

    /// <summary>
    /// Gets or sets the copy that was kept.
    /// </summary>
    public string PlaceId { get; set; }

    /// <summary>
    /// Gets or sets the moment in the time zone of the user.
    /// </summary>
    public DateTime? Moment { get; set; }

    /// <summary>
    /// Gets or sets the site.
    /// </summary>
    [BindNever]
    public SiteBackupSubject Site { get; set; }

    /// <summary>
    /// Gets or sets what the site is restored to.
    /// </summary>
    [BindNever]
    public SiteRestoreKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment the restored site shows, when it isn't chosen on the page.
    /// </summary>
    [BindNever]
    public DateTime? PointUtc { get; set; }

    /// <summary>
    /// Gets or sets the moments that can be chosen.
    /// </summary>
    [BindNever]
    public SiteMomentRange Range { get; set; }

    /// <summary>
    /// Gets or sets the word for child tenants.
    /// </summary>
    [BindNever]
    public string SitesLabel { get; set; }
}
