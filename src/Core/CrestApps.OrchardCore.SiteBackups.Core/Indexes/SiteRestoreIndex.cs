using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.SiteBackups.Core.Indexes;

/// <summary>
/// Finds the restores of a site.
/// </summary>
public sealed class SiteRestoreIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the identifier of the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets what the site is restored to.
    /// </summary>
    public SiteRestoreKind Kind { get; set; }

    /// <summary>
    /// Gets or sets whether it waits, is being done, is complete or failed.
    /// </summary>
    public LeasedWorkItemStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
