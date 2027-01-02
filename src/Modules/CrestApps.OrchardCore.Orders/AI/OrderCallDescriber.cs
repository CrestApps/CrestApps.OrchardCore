using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Says what canceling an order, or e-mailing its invoice or confirmation, would do: the order, the customer and the
/// amount, read from the order.
/// </summary>
internal sealed class OrderCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OrderCallDescriber(IStringLocalizer<OrderCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (order, _) = await OrdersAIToolBase.FindOrderAsync(arguments.Services, arguments, cancellationToken);

        if (order is null)
        {
            return S["This will be refused: the order was not found."];
        }

        return toolName switch
        {
            CancelOrderTool.TheName => DescribeCancel(arguments, order),
            SendOrderInvoiceTool.TheName => DescribeInvoice(order),
            ResendOrderConfirmationTool.TheName => DescribeConfirmation(order),
            _ => null,
        };
    }

    private string DescribeCancel(AIFunctionArguments arguments, Order order)
    {
        if (order.Status == OrderStatus.Canceled)
        {
            return S["This will be refused: order {0} is canceled already.", order.OrderNumber];
        }

        var restocks = AIModuleTools.TryReadBool(arguments, "restock", out var restock) && restock == true;

        return restocks
            ? S["Cancel order {0} of {1}, {2}, and put its items back into stock. Nothing is refunded by this.", order.OrderNumber, CustomerOf(order), TotalOf(order)]
            : S["Cancel order {0} of {1}, {2}. Nothing is refunded by this.", order.OrderNumber, CustomerOf(order), TotalOf(order)];
    }

    private string DescribeInvoice(Order order)
        => order.Invoice is null || order.Status is OrderStatus.Paid or OrderStatus.Canceled
            ? S["This will be refused: order {0} has no open invoice to send.", order.OrderNumber]
            : order.Quote is null
                ? S["E-mail {0} the invoice of order {1}, {2}, with the link that pays it.", CustomerOf(order), order.OrderNumber, TotalOf(order)]
                : S["E-mail {0} the quote of order {1}, {2}.", CustomerOf(order), order.OrderNumber, TotalOf(order)];

    private string DescribeConfirmation(Order order)
        => order.Status != OrderStatus.Paid || string.IsNullOrWhiteSpace(order.CustomerEmail)
            ? S["This will be refused: order {0} has no confirmation to send, or no customer e-mail address.", order.OrderNumber]
            : S["E-mail the confirmation of order {0} to {1} again.", order.OrderNumber, order.CustomerEmail];

    private string CustomerOf(Order order)
        => new[] { order.CustomerName, order.CustomerEmail }.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? S["the customer"];

    private static string TotalOf(Order order)
        => AIToolCallText.Money(order.Total ?? 0m, order.Currency);
}
