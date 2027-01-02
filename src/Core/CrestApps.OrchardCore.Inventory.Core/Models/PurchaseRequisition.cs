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
