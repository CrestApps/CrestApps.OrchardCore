namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// Asks for a site to be restored.
/// </summary>
public sealed class SiteRestoreRequest
{
    /// <summary>
    /// Gets the site.
    /// </summary>
    public string SiteId { get; init; }

    /// <summary>
    /// Gets what it is restored to.
    /// </summary>
    public SiteRestoreKind Kind { get; init; }

    /// <summary>
    /// Gets the backup, for <see cref="SiteRestoreKind.Backup"/> and <see cref="SiteRestoreKind.Drill"/>.
    /// </summary>
    public string BackupId { get; init; }

    /// <summary>
    /// Gets the UTC moment, for <see cref="SiteRestoreKind.Moment"/>.
    /// </summary>
    public DateTime? MomentUtc { get; init; }

    /// <summary>
    /// Gets the copy that was kept, for <see cref="SiteRestoreKind.Previous"/>.
    /// </summary>
    public string PlaceId { get; init; }

    /// <summary>
    /// Gets the name of the user who asks.
    /// </summary>
    public string RequestedBy { get; init; }
}
