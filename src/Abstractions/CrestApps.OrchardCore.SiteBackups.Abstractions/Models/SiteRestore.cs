using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// One restore of a site, from the moment it is asked for.
/// </summary>
public sealed class SiteRestore : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets the identifier of the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets the name of the site when it was asked for.
    /// </summary>
    public string SiteName { get; set; }

    /// <summary>
    /// Gets or sets what the site is restored to.
    /// </summary>
    public SiteRestoreKind Kind { get; set; }

    /// <summary>
    /// Gets or sets how far it is.
    /// </summary>
    public SiteRestoreStage Stage { get; set; }

    /// <summary>
    /// Gets or sets the backup.
    /// </summary>
    public string BackupId { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment the restored site shows.
    /// </summary>
    public DateTime? RestorePointUtc { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the restored copy beside the site.
    /// </summary>
    public string PlaceId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who asked for it.
    /// </summary>
    public string RequestedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was done or given up.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets why it failed: one of <see cref="SiteBackupErrors"/>.
    /// </summary>
    public string Error { get; set; }

    /// <inheritdoc/>
    public LeasedWorkItemStatus Status { get; set; }

    /// <inheritdoc/>
    public string OwnerToken { get; set; }

    /// <inheritdoc/>
    public long FenceToken { get; set; }

    /// <inheritdoc/>
    public int AttemptCount { get; set; }

    /// <inheritdoc/>
    public DateTime NextAttemptUtc { get; set; }

    /// <inheritdoc/>
    public string LastError { get; set; }

    /// <summary>
    /// Gets whether it waits or is being done.
    /// </summary>
    public bool IsOpen => Status is LeasedWorkItemStatus.Pending or LeasedWorkItemStatus.Claimed;

    /// <summary>
    /// Gets whether it ended well.
    /// </summary>
    public bool IsComplete => Status == LeasedWorkItemStatus.Completed;
}
