using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Units of one stock item asked for, and how far they have come.
/// </summary>
public sealed class PurchaseRequisitionLine
{
    /// <summary>
    /// Gets or sets the line's id, unique in the requisition.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets the stock item asked for.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the stock item's title when it was asked for.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the stock item's SKU when it was asked for.
    /// </summary>
    public string Sku { get; set; }

    /// <summary>
    /// Gets or sets how many units are asked for.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets the estimated cost of one unit, in the requisition's currency.
    /// </summary>
    public decimal UnitCost { get; set; }

    /// <summary>
    /// Gets or sets the supplier's account the units are bought from, or <see langword="null"/> until purchasing picks
    /// one.
    /// </summary>
    public string SupplierAccountId { get; set; }

    /// <summary>
    /// Gets or sets the supplier's name.
    /// </summary>
    public string Supplier { get; set; }

    /// <summary>
    /// Gets or sets the purchase order the units are ordered on, or <see langword="null"/>.
    /// </summary>
    public string PurchaseOrderId { get; set; }

    /// <summary>
    /// Gets or sets the number of that purchase order.
    /// </summary>
    public string PurchaseOrderNumber { get; set; }

    /// <summary>
    /// Gets or sets the line of that purchase order.
    /// </summary>
    public string PurchaseOrderLineId { get; set; }

    /// <summary>
    /// Gets or sets how many units were held for the demand from what was in stock, instead of being ordered.
    /// </summary>
    public int FromStock { get; set; }

    /// <summary>
    /// Gets or sets how many of the ordered units have arrived.
    /// </summary>
    public int Received { get; set; }

    /// <summary>
    /// Gets or sets how many units were delivered for the demand.
    /// </summary>
    public int Delivered { get; set; }

    /// <summary>
    /// Gets or sets the line of the record it came from, such as the estimate's line, or <see langword="null"/>.
    /// </summary>
    public string SourceLineId { get; set; }

    /// <summary>
    /// Gets how many units still have to be ordered: those neither ordered, taken from stock nor received (on an order
    /// canceled after some of them arrived).
    /// </summary>
    [JsonIgnore]
    public int ToOrder
        => string.IsNullOrEmpty(PurchaseOrderId) ? Math.Max(0, Quantity - FromStock - Received) : 0;

    /// <summary>
    /// Gets how many units are ready to deliver: taken from stock or received, less those delivered.
    /// </summary>
    [JsonIgnore]
    public int ReadyToDeliver
        => Math.Max(0, FromStock + Received - Delivered);
}
