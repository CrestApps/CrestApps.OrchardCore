using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Indexes assets by number, name, type, owner, parent, state and serial number.
/// </summary>
public sealed class AssetIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the asset number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets who owns it.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the customer or company that owns it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the parent asset.
    /// </summary>
    public string ParentAssetId { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the serial number.
    /// </summary>
    public string SerialNumber { get; set; }

    /// <summary>
    /// Gets or sets the life cycle state, or <see langword="null"/>.
    /// </summary>
    public string LifecycleState { get; set; }

    /// <summary>
    /// Gets or sets the warranty's last day as a number such as 20261120, or <see langword="null"/>.
    /// </summary>
    public int? WarrantyEndDay { get; set; }
}
