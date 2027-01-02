using CrestApps.OrchardCore.Assets.Models;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// An attribute row of the asset type editor.
/// </summary>
public class AssetAttributeEditModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the kind of value.
    /// </summary>
    public AssetAttributeKind Kind { get; set; }
}
