using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.AccountingSync.Core.Indexes;

/// <summary>
/// Maps a sync log entry to its key, provider, kind, the ids on both sides, its status and when it was queued, for the
/// once-only checks and the log.
/// </summary>
public sealed class AccountingSyncEntryIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the key.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the provider.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the site's record.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the record at the accounting package.
    /// </summary>
    public string ExternalId { get; set; }

    /// <summary>
    /// Gets or sets the state of the entry.
    /// </summary>
    public LeasedWorkItemStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the entry was queued (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
