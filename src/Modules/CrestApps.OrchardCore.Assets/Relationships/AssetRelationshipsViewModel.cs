using Microsoft.AspNetCore.Mvc.Rendering;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Relationships;

/// <summary>
/// What the Relationships card of an asset's page shows.
/// </summary>
public class AssetRelationshipsViewModel
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets whether the person may change the relationships.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets the configuration items the asset is linked to.
    /// </summary>
    public IReadOnlyList<AssetRelationshipItem> Relationships { get; set; } = [];

    /// <summary>
    /// Gets or sets the first assets a failure would impact.
    /// </summary>
    public IReadOnlyList<AssetRelationshipItem> Impact { get; set; } = [];

    /// <summary>
    /// Gets or sets how many assets a failure would impact.
    /// </summary>
    public int ImpactCount { get; set; }

    /// <summary>
    /// Gets or sets the kinds a person may pick.
    /// </summary>
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];
}
