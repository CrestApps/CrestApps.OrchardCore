using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Shipping.Models;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// The serial numbers of the serialized items an order ships, kept by stock tracking such as Inventory's Serial and
/// Lot Tracking. Shipping asks it which lines take serial numbers, so the shipment form offers a picker, and lets it
/// fill and check a shipment's serial numbers before the shipment is made and again before it leaves; the units leave
/// stock through <see cref="IShipmentEventHandler.ShippedAsync"/>.
/// </summary>
public interface IShipmentSerialNumbers
{
    /// <summary>
    /// Gets the order's lines that take serial numbers when they ship, each with the address of the search of the
    /// serial numbers that can go, for the shipment form's picker.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The search address by order line id; a line left out takes no serial numbers.</returns>
    Task<IReadOnlyDictionary<string, string>> GetPickersAsync(Order order, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fills the serial numbers a shipment's lines are missing, the units received first first, and checks every serial
    /// number is in stock where the order's units were sold from and in no other shipment of the order still to leave.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="shipment">The shipment, with its lines' serial numbers as chosen.</param>
    /// <param name="others">The order's other shipments.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the shipment is refused, or nothing.</returns>
    Task<IReadOnlyList<string>> PrepareAsync(Order order, Shipment shipment, IReadOnlyList<Shipment> others, CancellationToken cancellationToken = default);
}
