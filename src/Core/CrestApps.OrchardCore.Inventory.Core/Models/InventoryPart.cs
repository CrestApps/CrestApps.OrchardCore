using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// How a product's stock is kept: whether it is counted at all, whether it may be sold when none is left, and when it
/// counts as low. The counts themselves are stock items, one per variant, not part of the content item.
/// </summary>
public sealed class InventoryPart : ContentPart
{
    /// <summary>
    /// Gets or sets whether the product's stock is counted. A product that isn't counted can always be bought.
    /// </summary>
    public bool TrackInventory { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the product may be sold when none is left, as a backorder.
    /// </summary>
    public bool AllowBackorder { get; set; }

    /// <summary>
    /// Gets or sets how few available units count as low stock, or <see langword="null"/> for the site's default.
    /// </summary>
    public int? LowStockThreshold { get; set; }

    /// <summary>
    /// Gets or sets when a product not out yet ships. With backorders allowed, buyers pre-order it until then while
    /// none are in stock.
    /// </summary>
    public DateTime? ReleaseDateUtc { get; set; }

    /// <summary>
    /// Gets or sets whether each unit is tracked by its serial number, or units by the lot they came in, when received
    /// and issued.
    /// </summary>
    public StockTracking Tracking { get; set; }

    /// <summary>
    /// Gets or sets the asset type a serialized unit becomes when it is delivered to a customer, or
    /// <see langword="null"/> for none.
    /// </summary>
    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets the supplier account the product is usually bought from, or <see langword="null"/>.
    /// </summary>
    public string PreferredSupplierAccountId { get; set; }
}

/// <summary>
/// How the units of a product are told apart.
/// </summary>
public enum StockTracking
{
    /// <summary>
    /// Units are only counted.
    /// </summary>
    None = 0,

    /// <summary>
    /// Each unit has its own serial number, recorded when it is received and issued.
    /// </summary>
    Serial = 1,

    /// <summary>
    /// Units come in lots (batches) with a lot number, recorded when they are received and issued.
    /// </summary>
    Lot = 2,
}
