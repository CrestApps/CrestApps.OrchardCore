using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// A backup of a site: first the work of taking it, then the record of what was taken. The backup itself is in the store.
/// </summary>
public sealed class SiteBackup : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets the identifier of the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets the name people knew the site by.
    /// </summary>
    public string SiteName { get; set; }

    /// <summary>
    /// Gets or sets why it was taken.
    /// </summary>
    public SiteBackupReason Reason { get; set; }

    /// <summary>
    /// Gets or sets who asked for it, or <see langword="null"/>.
    /// </summary>
    public string RequestedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment the backup shows, or <see langword="null"/> while it isn't complete.
    /// </summary>
    public DateTime? TakenUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was complete or given up.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets why it failed, as one of <see cref="SiteBackupErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the size of the database in bytes.
    /// </summary>
    public long DatabaseSize { get; set; }

    /// <summary>
    /// Gets or sets how many files it has.
    /// </summary>
    public int FileCount { get; set; }

    /// <summary>
    /// Gets or sets the size of the files in bytes.
    /// </summary>
    public long FilesSize { get; set; }

    /// <summary>
    /// Gets or sets how many bytes the store had to take for it. Content an earlier backup has is not stored again.
    /// </summary>
    public long StoredSize { get; set; }

    /// <summary>
    /// Gets or sets how many files disappeared or couldn't be read meanwhile.
    /// </summary>
    public int MissingFileCount { get; set; }

    /// <summary>
    /// Gets or sets whether the keys that protect the site's secrets are in it.
    /// </summary>
    public bool HasDataProtectionKeys { get; set; }

    /// <summary>
    /// Gets or sets the version of the application that ran the site.
    /// </summary>
    public string BuildVersion { get; set; }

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
    /// Gets whether the backup is complete and in the store.
    /// </summary>
    public bool IsComplete => Status == LeasedWorkItemStatus.Completed && TakenUtc is not null;

    /// <summary>
    /// Gets whether it still waits or is being taken.
    /// </summary>
    public bool IsOpen => Status is LeasedWorkItemStatus.Pending or LeasedWorkItemStatus.Claimed;
}
