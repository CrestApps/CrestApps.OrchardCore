using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Units of a stock item told apart: one unit with its serial number, or a lot (batch) of units with its lot number
/// (plan M16). Recorded when the units are received for a purchase order, and when they are issued, such as delivered
/// for a requisition; a serialized unit delivered to a customer can become an asset.
/// </summary>
public sealed class TrackedUnit : CatalogItem
{
    /// <summary>
    /// Gets or sets the stock item the units are of.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the stock item's title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the stock item's SKU.
    /// </summary>
    public string Sku { get; set; }

    /// <summary>
    /// Gets or sets whether it is one serialized unit or a lot.
    /// </summary>
    public StockTracking Kind { get; set; } = StockTracking.Serial;

    /// <summary>
    /// Gets or sets the serial number or the lot number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the location the units are kept at.
    /// </summary>
    public string LocationId { get; set; } = InventoryConstants.DefaultLocationId;

    /// <summary>
    /// Gets or sets how many units were received: one for a serial number.
    /// </summary>
    public int Quantity { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many of them were issued.
    /// </summary>
    public int Issued { get; set; }

    /// <summary>
    /// Gets or sets where they stand.
    /// </summary>
    public TrackedUnitStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the last day a lot may be used, or <see langword="null"/>.
    /// </summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets the purchase order the units were received for, or <see langword="null"/>.
    /// </summary>
    public string PurchaseOrderId { get; set; }

    /// <summary>
    /// Gets or sets that purchase order's number.
    /// </summary>
    public string PurchaseOrderNumber { get; set; }

    /// <summary>
    /// Gets or sets when the units were received.
    /// </summary>
    public DateTime ReceivedUtc { get; set; }

    /// <summary>
    /// Gets or sets the asset a serialized unit became when delivered to a customer, or <see langword="null"/>.
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets a note.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets each issue of the units, oldest first.
    /// </summary>
    public List<TrackedUnitIssue> Issues { get; set; } = [];

    /// <summary>
    /// Gets or sets each move of the units between locations and each return of them to stock, oldest first.
    /// </summary>
    public List<TrackedUnitMove> Moves { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets how many units are still in stock.
    /// </summary>
    [JsonIgnore]
    public int Remaining
        => Math.Max(0, Quantity - Issued);
}

/// <summary>
/// Units of a tracked unit issued: what for, to whom and when.
/// </summary>
public sealed class TrackedUnitIssue
{
    /// <summary>
    /// Gets or sets the record the units were issued for, such as a purchase requisition or a ticket.
    /// </summary>
    public RecordRef IssuedFor { get; set; }

    /// <summary>
    /// Gets or sets the line of that record, such as the order line sold, or <see langword="null"/>.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets the customer account they went to, or <see langword="null"/>.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the user id of the customer they went to when there's no account, such as the buyer of an order,
    /// or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the location they left.
    /// </summary>
    public string LocationId { get; set; }

    /// <summary>
    /// Gets or sets how many of them came back to stock since.
    /// </summary>
    public int Returned { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who issued them.
    /// </summary>
    public string ActorName { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}

/// <summary>
/// Units of a tracked unit moved: to another location, or back to stock after they were issued.
/// </summary>
public sealed class TrackedUnitMove
{
    /// <summary>
    /// Gets or sets whether they moved between locations or came back.
    /// </summary>
    public TrackedUnitMoveKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the location they left, or <see langword="null"/> when they came back from a customer.
    /// </summary>
    public string FromLocationId { get; set; }

    /// <summary>
    /// Gets or sets the location they went to.
    /// </summary>
    public string ToLocationId { get; set; }

    /// <summary>
    /// Gets or sets the record they came back from, such as the order returned, or <see langword="null"/>.
    /// </summary>
    public RecordRef ReturnedFrom { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who moved them.
    /// </summary>
    public string ActorName { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}

/// <summary>
/// How tracked units moved.
/// </summary>
public enum TrackedUnitMoveKind
{
    /// <summary>
    /// Moved from one location to another.
    /// </summary>
    Transferred = 0,

    /// <summary>
    /// Came back to stock after they were issued, such as returned by the customer.
    /// </summary>
    Returned = 1,
}

/// <summary>
/// Where tracked units stand.
/// </summary>
public enum TrackedUnitStatus
{
    /// <summary>
    /// In stock, at its location.
    /// </summary>
    InStock = 0,

    /// <summary>
    /// Issued: every unit left stock.
    /// </summary>
    Issued = 1,
}
