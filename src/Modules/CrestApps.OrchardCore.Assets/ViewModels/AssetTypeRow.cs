using CrestApps.OrchardCore.Assets.Models;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// A row of the asset type list.
/// </summary>
public sealed class AssetTypeRow
{
    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public AssetType Type { get; set; }

    /// <summary>
    /// Gets or sets how many assets are of the type.
    /// </summary>
    public int AssetCount { get; set; }
}
