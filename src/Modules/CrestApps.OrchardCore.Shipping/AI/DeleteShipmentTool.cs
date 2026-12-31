using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Shipping.AI;

/// <summary>
/// Removes a shipment that has not left yet and puts its items back among those still to ship, through the Delete
/// action of the order page (<see cref="IShipmentService.DeleteAsync"/>). Committed at once.
/// </summary>
internal sealed class DeleteShipmentTool : ShippingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteShipment";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "shipmentId": {
          "type": "string",
          "description": "The pending shipment's id, from getOrderFulfillment."
        }
      },
      "required": ["shipmentId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Removes a shipment that has not left yet and puts its items back among those still to ship. A shipment with a label that was paid for is not removed from here.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (shipment, error) = await FindShipmentAsync(services, arguments, cancellationToken);

        if (shipment is null)
        {
            return error;
        }

        // Nothing is removed while a label is being bought for it.
        var (locker, locked) = await ShipmentLabels.TryLockAsync(services.GetRequiredService<IDistributedLock>(), shipment.ItemId);

        if (!locked)
        {
            return $"Nothing was done: a label is being bought for shipment {shipment.Number} right now. Read the shipment again with getOrderFulfillment in your next message.";
        }

        await using (locker)
        {
            // Let go of, so it is read again as it is inside the lock.
            services.GetRequiredService<ISession>().Detach(shipment, ShippingConstants.CollectionName);
            (shipment, error) = await FindShipmentAsync(services, arguments, cancellationToken);

            return shipment is null ? error : await DeleteAsync(shipment, services);
        }
    }

    private static async Task<object> DeleteAsync(Shipment shipment, IServiceProvider services)
    {
        // Its label was paid for and goes with it, which a person confirms on the order's page.
        if (!string.IsNullOrEmpty(shipment.LabelUrl))
        {
            return $"Nothing was done: shipment {shipment.Number} has a label that was paid for, and removing the shipment loses it. Someone who no longer needs the label can remove the shipment on the order's page.";
        }

        var result = await services.GetRequiredService<ShipmentSaver>().TryDeleteAsync(services.GetRequiredService<IShipmentService>(), shipment);

        if (result is null)
        {
            return ChangedMessage;
        }

        if (!result.Succeeded)
        {
            return $"Nothing was done: shipment {shipment.Number} is {ToCamel(shipment.Status.ToString())}; only a shipment that has not left can be removed.";
        }

        return Json(new
        {
            id = shipment.ItemId,
            number = shipment.Number,
            orderNumber = shipment.OrderNumber,
            message = $"Shipment {shipment.Number} was removed, and its items put back among those still to ship.",
        });
    }
}
