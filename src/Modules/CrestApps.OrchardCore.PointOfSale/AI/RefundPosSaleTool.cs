using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.PointOfSale.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.PointOfSale.AI;

/// <summary>
/// Refunds a sale at a register, as the till app's return does (<see cref="PosReturnService"/>): a register sale, or an
/// online order for a caller who manages orders; all of what can still be refunded or an amount, the card refunded first;
/// its items restocked unless told not to; and what the card didn't cover given back in cash out of the register's open
/// drawer. It moves money, so it asks for approval. The order's refund and the drawer's cash movement are committed
/// together at the end.
/// </summary>
internal sealed class RefundPosSaleTool : RegisterShiftToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "refundPosSale";

    private const string Refused = "Nothing was refunded";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "registerId": {
          "type": "string",
          "description": "The register the return is made at, from listRecords with kind posRegister. It needs an open shift: cash given back comes out of its drawer."
        },
        "orderId": {
          "type": "string",
          "description": "The paid order's id: a register sale, or an online order if you manage orders."
        },
        "amount": {
          "type": "number",
          "description": "The amount to refund, more than 0, with at most two decimals. Leave it out to refund all that can still be refunded."
        },
        "currency": {
          "type": "string",
          "description": "The order's currency, such as USD; needed with an amount."
        },
        "reason": {
          "type": "string",
          "description": "Why, such as Wrong size. Defaults to Returned at the till."
        },
        "restock": {
          "type": "boolean",
          "description": "Whether the items go back in stock. Defaults to true."
        }
      },
      "required": ["registerId", "orderId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Refunds a paid sale at a register with an open shift: all of it or an amount, card first, restocking the items unless told not to; what the card didn't cover is given back in cash from the drawer. A refund can't be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!TryReadDecimal(arguments, "amount", out var amount))
        {
            return $"{Refused}: give the amount as a number, such as 19.99, or leave it out to refund all of it.";
        }

        if (amount is { } given && (given <= 0m || !IsWholeCents(given)))
        {
            return $"{Refused}: the amount is more than 0, with at most two decimals. Leave it out to refund all of it.";
        }

        var registerId = ReadString(arguments, "registerId");

        if (await FindRegisterAsync(services, caller, registerId, cancellationToken) is not { } register)
        {
            return $"{Refused}: there's no register with the id '{registerId}' you may sell at. Find registers with listRecords and the kind posRegister.";
        }

        var returns = services.GetRequiredService<PosReturnService>();
        var orderId = ReadString(arguments, "orderId");

        // A till returns the store's register sales; an online order is returned there only by staff who manage orders.
        if (await returns.FindReturnableAsync(orderId, caller, cancellationToken) is not { } order)
        {
            return $"{Refused}: there's no paid order with the id '{orderId}' you may return.";
        }

        if (amount is not null && !string.Equals(ReadString(arguments, "currency"), order.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return $"{Refused}: order {order.OrderNumber} is in {order.Currency}; give the amount in {order.Currency}.";
        }

        var result = await returns.ReturnAsync(register, order, amount, ReadString(arguments, "reason"), ReadBool(arguments, "restock") != false, caller, cancellationToken);

        if (result.ShiftClosed)
        {
            return $"{Refused}: register '{register.Name}' has no open shift. Open one with openRegisterShift: cash given back comes out of its drawer.";
        }

        if (!result.Succeeded)
        {
            return $"{Refused}: {string.Join(" ", result.Errors)}";
        }

        if (await CommitAsync(services, "The refund may not have been kept", cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return Json(new
        {
            orderId = order.ItemId,
            orderNumber = order.OrderNumber,
            currency = order.Currency,
            refunded = result.Refunded,
            cashBack = result.CashBack,
            shiftId = result.ShiftId,
            messages = result.Messages,
            message = result.CashBack > 0m
                ? $"Order {order.OrderNumber} was refunded {Money(result.Refunded, order.Currency)}. Give the buyer {Money(result.CashBack, order.Currency)} in cash from the drawer; it was recorded as taken out."
                : $"Order {order.OrderNumber} was refunded {Money(result.Refunded, order.Currency)}.",
        });
    }
}
