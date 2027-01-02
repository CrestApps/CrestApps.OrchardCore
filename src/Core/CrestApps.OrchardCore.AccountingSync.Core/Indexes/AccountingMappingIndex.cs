using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.AccountingSync.Core.Indexes;

/// <summary>
/// Maps a mapping to its provider, kind and the ids on both sides, for lookups and the list.
/// </summary>
public sealed class AccountingMappingIndex : CatalogItemIndex
{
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
}
