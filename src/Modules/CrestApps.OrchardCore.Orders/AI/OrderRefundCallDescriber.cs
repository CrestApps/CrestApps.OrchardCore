using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Says how much of which order a call gives back, and how, before a person approves it.
/// </summary>
internal sealed class OrderRefundCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderRefundCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OrderRefundCallDescriber(
        IStringLocalizer<OrderRefundCallDescriber> stringLocalizer)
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

        // The checks of the tool, so an amount that can't be refunded never reads like one that can.
        var (request, _) = await OrderRefundAIToolBase.ReadRefundAsync(arguments.Services, arguments, order, string.Empty, cancellationToken);

        if (request is null)
        {
            var money = await arguments.Services.GetRequiredService<IOrderOperationsService>().GetMoneyAsync(order, cancellationToken);

            return money.Refundable > 0m
                ? S["This will be refused: {0} can still be refunded on order {1}, and what the call gives does not fit that.", AIToolCallText.Money(money.Refundable, order.Currency), order.OrderNumber]
                : S["This will be refused: nothing paid for order {0} can be refunded.", order.OrderNumber];
        }

        var amount = AIToolCallText.Money(request.Amount, order.Currency);
        var customer = order.CustomerName ?? order.CustomerEmail;
        var text = (request.AsStoreCredit, request.Return) switch
        {
            (true, _) => S["Give {0} {1} back on order {2} as store credit.", customer, amount, order.OrderNumber],
            (_, { } orderReturn) => S["Refund {0} {1} on order {2} for return {3}, through how they paid, and close the return.", customer, amount, order.OrderNumber, orderReturn.Number],
            _ => S["Refund {0} {1} on order {2}, through how they paid.", customer, amount, order.OrderNumber],
        };

        return request.Restock
            ? $"{text.Value} {S["The items go back into stock. This can't be undone."].Value}"
            : $"{text.Value} {S["This can't be undone."].Value}";
    }
}
