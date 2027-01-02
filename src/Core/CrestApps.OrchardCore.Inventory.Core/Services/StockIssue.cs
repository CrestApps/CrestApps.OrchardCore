using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Units leaving stock for a record: delivered for a purchase requisition, fitted for a ticket, handed to a customer.
/// </summary>
public sealed class StockIssue
{
    /// <summary>
    /// Gets or sets the stock item.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the location the units leave; <see langword="null"/> is the default location.
    /// </summary>
    public string LocationId { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units, one per unit, for a serialized item.
    /// </summary>
    public IReadOnlyList<string> SerialNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a serialized item given no serial numbers takes the units received first at the location,
    /// for an issue nobody picks the units of, such as an order picked up at the counter.
    /// </summary>
    public bool PickOldestFirst { get; set; }

    /// <summary>
    /// Gets or sets the lot the units come from, or <see langword="null"/> to take the oldest lots first.
    /// </summary>
    public string LotNumber { get; set; }

    /// <summary>
    /// Gets or sets the record the units are issued for, such as a purchase requisition.
    /// </summary>
    public RecordRef IssuedFor { get; set; }

    /// <summary>
    /// Gets or sets the line of <see cref="IssuedFor"/>, such as the order line sold, or <see langword="null"/>.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets the customer account the units go to, or <see langword="null"/>.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the user id of the customer the units go to when there's no account, such as the buyer of an order,
    /// or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets whether the units already left the count on hand, such as units sold when their order was paid:
    /// only their serial numbers or lots are issued, and the count isn't taken again.
    /// </summary>
    public bool StockAlreadyTaken { get; set; }

    /// <summary>
    /// Gets or sets whether the units held for <see cref="IssuedFor"/> are used first: they are let go, then issued.
    /// </summary>
    public bool FromHold { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}
