using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// One line of a purchase order, so an order is found by what is on it and an item's stock on the way can be read.
/// </summary>
public sealed class PurchaseOrderLineIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the identifier of the purchase order the line is on.
    /// </summary>
    public string PurchaseOrderId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the stock item that is ordered.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the item's SKU, upper-cased.
    /// </summary>
    public string NormalizedSku { get; set; }

    /// <summary>
    /// Gets or sets the item's title, upper-cased.
    /// </summary>
    public string NormalizedTitle { get; set; }

    /// <summary>
    /// Gets or sets the units still to come: zero on an order that is a draft, received or canceled.
    /// </summary>
    public int Incoming { get; set; }
}
