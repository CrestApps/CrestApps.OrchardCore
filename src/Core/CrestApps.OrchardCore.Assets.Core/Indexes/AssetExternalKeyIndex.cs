using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// One row per key another system knows an asset by, so a discovered device finds its asset.
/// </summary>
public sealed class AssetExternalKeyIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the system.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the key in that system.
    /// </summary>
    public string Key { get; set; }
}
