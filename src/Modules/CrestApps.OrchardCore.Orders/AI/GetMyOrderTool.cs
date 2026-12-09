using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Shows one of the signed-in buyer's own orders as their account's order page does
/// (<see cref="AccountOrderService.FindOwnAsync"/>): lines, totals, status, the quote, the link to its invoice, the link
/// that pays it while it is unpaid (<see cref="OrderPayLinks"/>), and, when Returns is on, what can still be returned
/// (<see cref="OrderReturnService.GetReturnableAsync"/>) with the reasons the store takes and the returns already asked
/// for. Someone else's order reads as not found; no address, phone or payment reference is returned.
/// </summary>
internal sealed class GetMyOrderTool : MyOrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMyOrder";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderId": {
          "type": "string",
          "description": "The order's id, from listMyOrders."
        },
        "orderNumber": {
          "type": "string",
          "description": "The order's number, when the id is not known."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows one of your own orders or quotes: its lines, totals, status and shipping status, the quote, the link to its invoice, the link that pays it while it is unpaid, and what can still be returned with the return reasons and the returns already asked for.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var accountOrders = AccountOrders(services);
        var (order, error) = await FindMyOrderAsync(services, arguments, found => accountOrders.CanViewAsync(caller, found), "Nothing was found", cancellationToken);

        if (order is null)
        {
            return error;
        }

        var accountPayPath = GetAdminPath(services, "AccountOrderPay", new { orderId = order.ItemId });
        var payLink = await services.GetRequiredService<OrderPayLinks>().GetPayUrlAsync(order, accountPayPath);
        var invoiceLink = await GetInvoiceLinkAsync(services, caller, accountOrders, order, cancellationToken);

        return Json(new
        {
            orderId = order.ItemId,
            number = order.OrderNumber,
            status = ToCamel(order.Status.ToString()),
            placed = await LocalTimeAsync(services, order.CreatedUtc),
            paid = await LocalTimeAsync(services, order.PaidUtc),
            canceled = order.Status == OrderStatus.Canceled ? await LocalTimeAsync(services, order.CanceledUtc) : null,
            fulfillment = order.FulfillmentStatus is { } fulfillment ? ToCamel(fulfillment.ToString()) : null,
            quote = order.Quote is { } quote
                ? new
                {
                    status = ToCamel(quote.Status.ToString()),
                    message = quote.Message,
                    sent = await LocalTimeAsync(services, quote.SentUtc),
                    expires = await LocalTimeAsync(services, quote.ExpiresUtc),
                    canDecline = QuoteService.CanDecline(order),
                }
                : null,
            purchaseOrderNumber = order.PurchaseOrderNumber,
            currency = order.Currency,
            lines = (order.Lines ?? []).Select(line => new
            {
                lineId = line.LineId,
                productId = line.ContentItemId,
                title = line.Title,
                variant = line.VariantTitle,
                sku = line.Sku,
                quantity = line.Quantity,
                unitPrice = line.QuotedUnitPrice ?? line.UnitPrice,
                lineTotal = line.LineTotal,
            }).ToArray(),
            subtotal = order.Subtotal,
            discounts = (order.Discounts ?? []).Select(discount => new
            {
                code = discount.Code,
                description = discount.Description,
                amount = discount.Amount,
            }).ToArray(),
            shipping = order.Shipping is { } shipping
                ? new
                {
                    method = shipping.Name,
                    amount = shipping.Amount,
                    pickup = shipping.IsPickup,
                }
                : null,
            tax = order.TaxAmount,
            total = order.Total ?? order.Subtotal,
            refunded = order.RefundedAmount > 0m ? order.RefundedAmount : (decimal?)null,
            orderPage = GetAdminPath(services, "AccountOrder", new { orderId = order.ItemId }),
            invoiceLink,
            payLink,
            returns = await DescribeReturnsAsync(services, order, cancellationToken),
        });
    }

    // The buyer's invoice, as the account's invoice page opens it: another module's invoice when one invoiced the order,
    // otherwise the store's own for a placed order.
    private static async Task<string> GetInvoiceLinkAsync(IServiceProvider services, ClaimsPrincipal caller, AccountOrderService accountOrders, Order order, CancellationToken cancellationToken)
    {
        if (!await accountOrders.CanOpenInvoiceAsync(caller, order))
        {
            return null;
        }

        if (await OrderDocumentLinks.GetInvoiceUrlAsync(services.GetServices<IOrderDocumentSender>(), order, forStaff: false, cancellationToken) is { } invoiceUrl)
        {
            return invoiceUrl;
        }

        return order.Status == OrderStatus.Draft ? null : GetAdminPath(services, "AccountOrderInvoice", new { orderId = order.ItemId });
    }

    // What can still be returned, with the store's reasons, and the returns asked for so far: only when Returns is on.
    private static async Task<object> DescribeReturnsAsync(IServiceProvider services, Order order, CancellationToken cancellationToken)
    {
        if (services.GetService<OrderReturnService>() is not { } returnService || services.GetService<IOrderReturnStore>() is not { } returnStore)
        {
            return null;
        }

        var returnable = order.Status == OrderStatus.Paid
            ? await returnService.GetReturnableAsync(order, cancellationToken)
            : new Dictionary<string, int>();
        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<ReturnSettings>();
        var requested = new List<object>();

        foreach (var orderReturn in await returnStore.ListByOrderAsync(order.ItemId, cancellationToken))
        {
            requested.Add(new
            {
                returnId = orderReturn.ItemId,
                number = orderReturn.Number,
                status = ToCamel(orderReturn.Status.ToString()),
                resolution = ToCamel(orderReturn.Resolution.ToString()),
                quantity = orderReturn.Quantity,
                asked = await LocalTimeAsync(services, orderReturn.CreatedUtc),
                storeMessage = orderReturn.StoreMessage,
                canWithdraw = orderReturn.Status == OrderReturnStatus.Requested,
            });
        }

        return new
        {
            returnable = (order.Lines ?? [])
                .Where(line => returnable.TryGetValue(line.LineId, out var left) && left > 0)
                .Select(line => new
                {
                    lineId = line.LineId,
                    title = OrderLineText.Describe(line),
                    quantity = returnable[line.LineId],
                })
                .ToArray(),
            reasons = settings.GetReasons(),
            allowExchanges = settings.AllowExchanges,
            windowDays = settings.WindowDays,
            requested,
            note = returnable.Count == 0 && order.Status == OrderStatus.Paid
                ? "Nothing of this order can be returned online any more; the store can help."
                : null,
        };
    }
}
