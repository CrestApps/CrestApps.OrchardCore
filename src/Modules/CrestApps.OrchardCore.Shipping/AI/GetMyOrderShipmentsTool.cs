using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Shipping.AI;

/// <summary>
/// Shows the signed-in buyer the shipments of one of their own paid orders, as the Shipments card of their order page
/// does (<see cref="BuyerShipmentService"/>): the ones that left, with carrier, tracking number and link, tracking status
/// and the latest tracking events, in the buyer's time zone. It acts only for the caller, takes no user, and answers
/// "not found" for an order that is someone else's, as the page does. Staff details (the packing note, the label and its
/// cost, shipments still being packed) are never returned.
/// </summary>
internal sealed class GetMyOrderShipmentsTool : ShippingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMyOrderShipments";

    private const int MaxTrackingEvents = 5;

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "orderId": { "type": "string", "description": "The order's id, from listMyOrders." },
            "orderNumber": { "type": "string", "description": "The order's number, as on the buyer's emails, when the id is not known." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows the shipments of one of the signed-in customer's own paid orders: carrier, tracking number and link, tracking status and events, and when each shipped or was delivered.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var orderId = ReadString(arguments, "orderId");
        var orderNumber = ReadString(arguments, "orderNumber");

        if (orderId is null && orderNumber is null)
        {
            return "Give the order's id or its number. Use listMyOrders to find it.";
        }

        var buyerShipments = services.GetRequiredService<BuyerShipmentService>();
        var order = await buyerShipments.FindOwnOrderAsync(caller, orderId, orderNumber, cancellationToken);

        // Someone else's order, an unpaid one and a missing one read the same.
        if (order is null)
        {
            return $"No paid order of yours has the {(orderId is not null ? $"id '{orderId}'" : $"number '{orderNumber}'")}. Use listMyOrders to find it.";
        }

        var isPickup = order.Shipping?.IsPickup == true;
        var shipments = new List<object>();

        foreach (var shipment in await buyerShipments.ListSentAsync(order, cancellationToken))
        {
            var events = new List<object>();

            foreach (var tracked in (shipment.TrackingEvents ?? []).OrderByDescending(entry => entry.Utc).Take(MaxTrackingEvents))
            {
                events.Add(new
                {
                    at = await LocalTimeAsync(services, tracked.Utc),
                    message = tracked.Message ?? tracked.Status,
                    location = tracked.Location,
                });
            }

            shipments.Add(new
            {
                number = shipment.Number,
                status = ToCamel(shipment.Status.ToString()),
                lines = shipment.Lines.Select(line => new { title = line.Title, quantity = line.Quantity }),
                carrier = shipment.Carrier,
                trackingNumber = shipment.TrackingNumber,
                trackingUrl = shipment.TrackingUrl,
                trackingStatus = shipment.TrackingStatus,
                trackingEvents = events,
                shippedAt = await LocalTimeAsync(services, shipment.ShippedUtc),
                deliveredAt = await LocalTimeAsync(services, shipment.DeliveredUtc),
                returnedAt = shipment.Status == ShipmentStatus.Returned ? await LocalTimeAsync(services, shipment.ReturnedUtc) : null,
            });
        }

        return Json(new
        {
            orderId = order.ItemId,
            orderNumber = order.OrderNumber,
            pickup = isPickup ? true : (bool?)null,
            shipments,
            message = shipments.Count == 0
                ? (isPickup ? "Nothing is ready for pickup yet." : "Nothing has shipped yet on this order.")
                : null,
        });
    }
}
