using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Lists the signed-in buyer's own orders as their account's Orders page does (<see cref="AccountOrderService.ListAsync"/>):
/// their placed orders, newest first, with status and total and whether money is still owed, and apart from them the
/// quotes and orders the store sent them to pay. It takes no customer or user id.
/// </summary>
internal sealed class ListMyOrdersTool : MyOrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyOrders";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "page": {
          "type": "integer",
          "description": "The page of placed orders, from 1."
        },
        "pageSize": {
          "type": "integer",
          "description": "Placed orders per page: 20 by default, at most 50."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists your own orders, newest first, with number, date, status, shipping status, total and whether money is still owed, and apart from them your quotes and the orders the store sent you to pay.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (page, pageSize) = ReadPaging(arguments);
        var list = await AccountOrders(services).ListAsync(GetUserId(caller), (page - 1) * pageSize, pageSize, cancellationToken);
        var orders = new List<object>();

        foreach (var order in list.Orders)
        {
            orders.Add(new
            {
                orderId = order.ItemId,
                number = order.OrderNumber,
                placed = await LocalTimeAsync(services, order.CreatedUtc),
                status = ToCamel(order.Status.ToString()),
                fulfillment = order.FulfillmentStatus is { } fulfillment ? ToCamel(fulfillment.ToString()) : null,
                total = order.Total ?? order.Subtotal,
                currency = order.Currency,
                refunded = order.RefundedAmount > 0m ? order.RefundedAmount : (decimal?)null,
                owed = list.OwedOrderIds.Contains(order.ItemId),
            });
        }

        var open = new List<object>();

        foreach (var draft in list.Open)
        {
            open.Add(new
            {
                orderId = draft.ItemId,
                number = draft.OrderNumber,
                kind = draft.Quote is not null ? "quote" : draft.Approval is not null ? "waitingForApproval" : "sentToPay",
                quoteStatus = draft.Quote is { } quote ? ToCamel(quote.Status.ToString()) : null,
                requested = await LocalTimeAsync(services, draft.Quote?.RequestedUtc ?? draft.CreatedUtc),
                total = draft.Quote?.Status == OrderQuoteStatus.Requested ? (decimal?)null : draft.Total ?? draft.Subtotal,
                currency = draft.Currency,
            });
        }

        return Json(new
        {
            orders,
            total = list.Count,
            page,
            pageSize,
            truncated = list.Count > page * pageSize,
            open,
            note = "getMyOrder shows one order with its lines, invoice and pay links, and what can still be returned.",
        });
    }
}
