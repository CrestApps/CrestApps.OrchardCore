using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// One row per asset a software license is installed on.
/// </summary>
public sealed class SoftwareLicenseAssetIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public string AssetId { get; set; }
}
