using System.Security.Claims;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Shipping.Services;

/// <summary>
/// The buyer's own view of an order's shipments, shared by the account API (<c>me/orders/{orderId}/shipments</c>) and
/// <c>getMyOrderShipments</c>: only a paid order of the signed-in buyer, who may see their own orders
/// (<see cref="OrderPermissions.ViewOwnOrders"/>), opens; anyone else's order reads as not found.
/// </summary>
public sealed class BuyerShipmentService
{
    private readonly IOrderStore _orders;
    private readonly IShipmentStore _shipments;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuyerShipmentService"/> class.
    /// </summary>
    /// <param name="orders">The order store.</param>
    /// <param name="shipments">The shipment store.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public BuyerShipmentService(IOrderStore orders, IShipmentStore shipments, IAuthorizationService authorizationService)
    {
        _orders = orders;
        _shipments = shipments;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Finds one of the buyer's own paid orders by its id or, when no id is given, its number.
    /// </summary>
    /// <param name="buyer">The signed-in buyer.</param>
    /// <param name="orderId">The order's id.</param>
    /// <param name="orderNumber">The order's number, used when no id is given.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The order, or <see langword="null"/> when it doesn't exist, isn't paid, or isn't the buyer's.</returns>
    public async Task<Order> FindOwnOrderAsync(ClaimsPrincipal buyer, string orderId, string orderNumber = null, CancellationToken cancellationToken = default)
    {
        var userId = buyer?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var order = !string.IsNullOrEmpty(orderId)
            ? await _orders.FindByIdAsync(orderId, cancellationToken)
            : !string.IsNullOrEmpty(orderNumber)
                ? await _orders.FindByNumberAsync(orderNumber, cancellationToken)
                : null;

        if (order is null ||
            order.Status != OrderStatus.Paid ||
            !string.Equals(order.UserId, userId, StringComparison.Ordinal) ||
            !await _authorizationService.AuthorizeAsync(buyer, OrderPermissions.ViewOwnOrders))
        {
            return null;
        }

        return order;
    }

    /// <summary>
    /// Lists every shipment of an order, the ones still being packed included.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<IReadOnlyList<Shipment>> ListAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return _shipments.ListByOrderAsync(order.ItemId, cancellationToken);
    }

    /// <summary>
    /// Lists the shipments the buyer's order page shows: the ones that left, not the ones still being packed.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IReadOnlyList<Shipment>> ListSentAsync(Order order, CancellationToken cancellationToken = default)
        => [.. (await ListAsync(order, cancellationToken)).Where(shipment => shipment.Status != ShipmentStatus.Pending)];
}
