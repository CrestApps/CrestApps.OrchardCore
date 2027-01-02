using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// A row of the asset list.
/// </summary>
public sealed class AssetRow
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public Asset Asset { get; set; }

    /// <summary>
    /// Gets or sets its type's name.
    /// </summary>
    public string TypeName { get; set; }

    /// <summary>
    /// Gets or sets the name of the asset it is part of.
    /// </summary>
    public string ParentName { get; set; }

    /// <summary>
    /// Gets or sets the name of the customer, company or contact that owns it.
    /// </summary>
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets today, for the warranty.
    /// </summary>
    public DateOnly Today { get; set; }
}
