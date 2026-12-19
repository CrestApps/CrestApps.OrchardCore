using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// A request to buy stock for a demand, such as the hardware of an accepted quote, a ticket or a project (plan M16).
/// Purchasing turns the submitted requisitions into purchase orders, one per supplier; what arrives for a requisition
/// is held for its demand until it is delivered.
/// </summary>
public sealed class PurchaseRequisition : CatalogItem
{
    /// <summary>
    /// Gets or sets the number staff know it by, such as <c>PR-1001</c>, from the purchase requisitions number series.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets what it is for, in a few words.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the record the stock is bought for, such as <c>Estimate:4a2f...</c>, or an empty reference for
    /// stock bought to keep.
    /// </summary>
    public RecordRef Demand { get; set; }

    /// <summary>
    /// Gets or sets the customer account the stock is for, or <see langword="null"/>. Serialized units delivered for the
    /// requisition become this account's assets.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public PurchaseRequisitionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the currency of its estimated unit costs.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the location the stock is received at.
    /// </summary>
    public string LocationId { get; set; } = InventoryConstants.DefaultLocationId;

    /// <summary>
    /// Gets or sets the day the stock is needed by, or <see langword="null"/>.
    /// </summary>
    public DateOnly? NeededBy { get; set; }

    /// <summary>
    /// Gets or sets a note for purchasing.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets what is asked for.
    /// </summary>
    public List<PurchaseRequisitionLine> Lines { get; set; } = [];

    /// <summary>
    /// Gets or sets the user who asked for it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who asked for it.
    /// </summary>
    public string Author { get; set; }

    /// <summary>
    /// Gets or sets when it was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was submitted to purchasing.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets when its stock was delivered for the demand.
    /// </summary>
    public DateTime? DeliveredUtc { get; set; }

    /// <summary>
    /// Gets the estimated cost of its lines, in its currency.
    /// </summary>
    [JsonIgnore]
    public decimal Total
        => Lines?.Sum(line => line.UnitCost * line.Quantity) ?? 0m;

    /// <summary>
    /// Gets whether its lines can still be changed by the person who asked: while it is a draft.
    /// </summary>
    [JsonIgnore]
    public bool IsDraft
        => Status == PurchaseRequisitionStatus.Draft;

    /// <summary>
    /// Gets whether it is closed: delivered or canceled.
    /// </summary>
    [JsonIgnore]
    public bool IsClosed
        => Status is PurchaseRequisitionStatus.Delivered or PurchaseRequisitionStatus.Canceled;
}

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

/// <summary>
/// Where a purchase requisition stands.
/// </summary>
public enum PurchaseRequisitionStatus
{
    /// <summary>
    /// Being put together by the person asking.
    /// </summary>
    Draft = 0,

    /// <summary>
    /// Sent to purchasing; waiting to be ordered.
    /// </summary>
    Submitted = 1,

    /// <summary>
    /// Every unit is ordered from a supplier or held from stock.
    /// </summary>
    Ordered = 2,

    /// <summary>
    /// Every unit is in, ready to deliver.
    /// </summary>
    Received = 3,

    /// <summary>
    /// Every unit was delivered for the demand.
    /// </summary>
    Delivered = 4,

    /// <summary>
    /// Stopped; what was held for it was let go.
    /// </summary>
    Canceled = 5,
}
