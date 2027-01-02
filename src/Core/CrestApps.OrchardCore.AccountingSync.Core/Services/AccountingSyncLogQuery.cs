using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// The filter of the sync log.
/// </summary>
public sealed class AccountingSyncLogQuery
{
    /// <summary>
    /// Gets or sets the state the entries are in, or <see langword="null"/> for every state.
    /// </summary>
    public LeasedWorkItemStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the kind of entries, or <see langword="null"/> for every kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets a text the key or one of the ids contains.
    /// </summary>
    public string Search { get; set; }
}
