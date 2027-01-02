using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Shipping.AI;

/// <summary>
/// Says which order a shipment goes to, or what a label costs, before a person allows the call.
/// </summary>
internal sealed class ShipmentCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShipmentCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ShipmentCallDescriber(IStringLocalizer<ShipmentCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // The permission to fulfill orders, which the access rule asks for, opens every order and shipment.
        if (ShippingAIToolBase.ReadString(arguments, "shipmentId") is null)
        {
            return toolName == ShipShipmentTool.TheName ? await DescribeOrderAsync(arguments, cancellationToken) : null;
        }

        var (shipment, _) = await ShippingAIToolBase.FindShipmentAsync(arguments.Services, arguments, cancellationToken);

        if (shipment is null)
        {
            return S["This will be refused: the shipment was not found."];
        }

        if (shipment.Status != ShipmentStatus.Pending)
        {
            return S["This will be refused: shipment {0} of order {1} has already left.", shipment.Number, shipment.OrderNumber];
        }

        return toolName switch
        {
            ShipShipmentTool.TheName => S["Mark shipment {0} of order {1} as shipped{2}. The buyer is told when shipped e-mails are on.", shipment.Number, shipment.OrderNumber, Tracking(arguments)],
            DeleteShipmentTool.TheName => S["Remove shipment {0} of order {1}. Its items are again among those to ship.", shipment.Number, shipment.OrderNumber],
            BuyShipmentLabelTool.TheName => await DescribeLabelAsync(arguments, shipment, cancellationToken),
            _ => null,
        };
    }

    private async Task<string> DescribeOrderAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (order, _) = await ShippingAIToolBase.FindOrderAsync(arguments.Services, arguments, cancellationToken);

        if (order is null)
        {
            return S["This will be refused: the order was not found."];
        }

        var items = await CountLeftAsync(arguments.Services, order, cancellationToken);

        return items == 0
            ? S["This will be refused: nothing of order {0} is left to ship.", order.OrderNumber]
            : S.Plural(items, "Ship the 1 item left of order {1}{2}. The buyer is told when shipped e-mails are on.", "Ship the {0} items left of order {1}{2}. The buyer is told when shipped e-mails are on.", order.OrderNumber, Tracking(arguments)).Value;
    }

    private async Task<string> DescribeLabelAsync(AIFunctionArguments arguments, Shipment shipment, CancellationToken cancellationToken)
    {
        var quoteId = ShippingAIToolBase.ReadString(arguments, "quoteId");
        var rateId = ShippingAIToolBase.ReadString(arguments, "rateId");
        var quote = quoteId is null ? null : await QuotedLabelCache.FindAsync(arguments.Services, quoteId, cancellationToken);

        // The price comes from the carrier's quote, never from what the model says.
        return quote?.Rates.FirstOrDefault(entry => string.Equals(entry.RateId, rateId, StringComparison.Ordinal)) is { } rate &&
            ShippingAIToolBase.TryReadDecimal(arguments, "amount", out var amount) && amount == rate.Amount
            ? S["Buy a {0} {1} label for shipment {2} of order {3}, for {4}.", rate.Carrier, rate.Service, shipment.Number, shipment.OrderNumber, AIToolCallText.Money(rate.Amount, rate.Currency)]
            : S["This will be refused: the price given for the label of shipment {0} is not one the carrier quoted.", shipment.Number];
    }

    private static async Task<int> CountLeftAsync(IServiceProvider services, Order order, CancellationToken cancellationToken)
        => (await services.GetRequiredService<IShipmentService>().GetRemainingAsync(order, cancellationToken)).Sum(entry => Math.Max(0, entry.Value));

    private string Tracking(AIFunctionArguments arguments)
    {
        var carrier = ShippingAIToolBase.ReadString(arguments, "carrier");
        var number = ShippingAIToolBase.ReadString(arguments, "trackingNumber");

        return carrier is null || number is null ? null : " " + S["with {0}, tracking number {1}", carrier, number].Value;
    }
}
