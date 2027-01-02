namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Units moved from one location to another, such as onto a technician's van.
/// </summary>
public sealed class StockTransfer
{
    /// <summary>
    /// Gets or sets the stock item.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the location the units leave.
    /// </summary>
    public string FromLocationId { get; set; }

    /// <summary>
    /// Gets or sets the location the units go to.
    /// </summary>
    public string ToLocationId { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units, one per unit, for a serialized item when serial numbers are
    /// tracked.
    /// </summary>
    public IReadOnlyList<string> SerialNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}
