namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// How the backups of a child tenant stand, in the list of child tenants.
/// </summary>
public class ChildTenantBackupViewModel
{
    /// <summary>
    /// Gets or sets the identifier of the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment the newest backup shows, or <see langword="null"/>.
    /// </summary>
    public DateTime? NewestUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the last backup failed.
    /// </summary>
    public bool HasFailed { get; set; }

    /// <summary>
    /// Gets or sets whether there should be a newer backup by now.
    /// </summary>
    public bool IsOverdue { get; set; }
}
