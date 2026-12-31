using System.Data.Common;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Handlers;

/// <summary>
/// Gives an order stored without a currency that of the payment that completes it. One that got its currency since gets the one
/// its buyer still paid it in, when that is another: such a payment was opened before, since no new one begins in another
/// currency than the order's. Canceling the order settles what was listed about it.
/// </summary>
internal sealed class OrderCurrencyEventHandler : OrderEventHandlerBase
{
    // Lazy, since the service reads the checkouts, whose handlers need the orders and these handlers with them.
    private readonly Lazy<OrderCurrencyService> _currencies;
    private readonly OrderCurrencyIssues _issues;
    private readonly IOrderStore _orders;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderCurrencyEventHandler"/> class.
    /// </summary>
    /// <param name="currencies">Finds the currency on record for an order.</param>
    /// <param name="issues">Lists for staff the orders whose currency they have to look at.</param>
    /// <param name="orders">The orders.</param>
    /// <param name="logger">The logger.</param>
    public OrderCurrencyEventHandler(
        Lazy<OrderCurrencyService> currencies,
        OrderCurrencyIssues issues,
        IOrderStore orders,
        ILogger<OrderCurrencyEventHandler> logger)
    {
        _currencies = currencies;
        _issues = issues;
        _orders = orders;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override async Task PaidAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
    {
        var order = context.Order;
        var before = order.Currency;

        try
        {
            if (string.IsNullOrEmpty(before))
            {
                await _currencies.Value.TryFillAsync(order, cancellationToken);
            }
            else
            {
                await _currencies.Value.FollowPaymentAsync(order, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or ConcurrencyException or DbException))
        {
            // The money arrived, so the order is paid whether its currency is found or not. A failed save is let through: it
            // discards the whole completion, which the checkout then runs again.
            _logger.LogError(exception, "The currency of paid order '{OrderNumber}' couldn't be found.", order.OrderNumber);
        }

        // Also when something failed after it was found, so what the order's note says is true.
        if (order.Currency != before)
        {
            await _orders.UpdateAsync(order, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public override async Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(context.Order.Currency))
        {
            await _issues.CloseAsync(context.Order, actorName: null, cancellationToken);
        }
    }
}
