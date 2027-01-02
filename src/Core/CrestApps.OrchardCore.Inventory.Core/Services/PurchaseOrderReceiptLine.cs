using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Units of a purchase order's line arriving, with the serial numbers or the lot they came with.
/// </summary>
public sealed class PurchaseOrderReceiptLine
{
    /// <summary>
    /// Gets or sets the line's id.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets how many units arrived.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units, one per unit, for a serialized item.
    /// </summary>
    public IReadOnlyList<string> SerialNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets the lot the units came in, for a lot-tracked item.
    /// </summary>
    public string LotNumber { get; set; }

    /// <summary>
    /// Gets or sets the last day the lot may be used, or <see langword="null"/>.
    /// </summary>
    public DateOnly? LotExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets the line of the purchase order, filled in by the receiver.
    /// </summary>
    public PurchaseOrderLine Line { get; set; }

    /// <summary>
    /// Gets or sets how many units were received, filled in by the receiver once they are.
    /// </summary>
    public int Received { get; set; }
}
