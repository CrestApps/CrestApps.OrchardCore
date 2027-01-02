using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.SiteBackups.Core.Indexes;

/// <summary>
/// Finds the backups of a site.
/// </summary>
public sealed class SiteBackupIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the identifier of the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets whether it waits, is being taken, is complete or failed.
    /// </summary>
    public LeasedWorkItemStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment it shows.
    /// </summary>
    public DateTime? TakenUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was complete or given up.
    /// </summary>
    public DateTime? EndedUtc { get; set; }
}
