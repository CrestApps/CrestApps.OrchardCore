using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Relationships;

/// <summary>
/// An asset in the Relationships card.
/// </summary>
public class AssetRelationshipItem
{
    /// <summary>
    /// Gets or sets the kind, read from the asset of the page.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the kind as people see it.
    /// </summary>
    public string KindName { get; set; }

    /// <summary>
    /// Gets or sets the other asset.
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets its name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets its number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets how many relationships away it is, in the impact list.
    /// </summary>
    public int Depth { get; set; }
}
