using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Closes the checkouts of an order that don't bill it as it is, or as staff are about to save it. They would keep what they hold,
/// such as the use of a promotion code, and its buyer gets a new one from the pay link.
/// </summary>
public sealed class OrderOpenCheckouts
{
    private readonly OrderPayments _payments;
    private readonly ICheckoutSessionStore _checkouts;
    private readonly ICheckoutEngine _engine;
    private readonly IOrderStore _orders;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderOpenCheckouts"/> class.
    /// </summary>
    /// <param name="payments">Lists every checkout the order was opened in.</param>
    /// <param name="checkouts">The checkouts, for the currency each one bills.</param>
    /// <param name="engine">Closes a checkout, and the payment its buyer opened in it.</param>
    /// <param name="orders">The orders.</param>
    public OrderOpenCheckouts(
        OrderPayments payments,
        ICheckoutSessionStore checkouts,
        ICheckoutEngine engine,
        IOrderStore orders)
    {
        _payments = payments;
        _checkouts = checkouts;
        _engine = engine;
        _orders = orders;
    }

    /// <summary>
    /// Closes the order's open checkouts that bill another currency than it's in. One stays open when a payment in it may still go
    /// through.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task CloseInOtherCurrenciesAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return CloseAsync(order, "The order is in another currency now.", order.Currency, cancellationToken);
    }

    /// <summary>
    /// Closes every open checkout of a draft that staff are about to save, whatever they changed.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The draft as it is stored now, or <see langword="null"/> when it can't be changed because a payment for it may still
    /// go through. And whether a checkout was closed.</returns>
    /// <exception cref="ConcurrencyException">The draft was changed, or its buyer began to pay it again, at the same moment.</exception>
    public async Task<(Order Draft, bool HasClosed)> PrepareChangeAsync(Order draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var (isClear, hasClosed) = await CloseAsync(draft, "The store changed the order.", exceptCurrency: null, cancellationToken);

        if (!isClear || !hasClosed)
        {
            return (isClear ? draft : null, hasClosed);
        }

        // Closing one commits, and the session forgets the draft it read. It's read again, so that saving it doesn't overwrite what
        // was stored meanwhile.
        var stored = await _orders.FindByIdAsync(draft.ItemId, cancellationToken);

        return stored is { Status: OrderStatus.Draft, Invoice: not null } && stored.ModifiedUtc == draft.ModifiedUtc
            ? (stored, true)
            : throw new ConcurrencyException(new Document { Type = nameof(Order) });
    }

    // Returns whether none is left, and whether one was closed, which commits and can't be undone.
    private async Task<(bool IsClear, bool HasClosed)> CloseAsync(Order order, string reason, string exceptCurrency, CancellationToken cancellationToken)
    {
        var hasClosed = false;

        foreach (var checkoutId in await _payments.GetOpenCheckoutsAsync(order, cancellationToken))
        {
            if (await _checkouts.GetAsync(checkoutId, cancellationToken) is not { } checkout ||
                (exceptCurrency is not null && string.Equals(OrderCurrencyService.GetBilledCurrency(checkout), exceptCurrency, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (await _engine.CloseUnpaidAsync(checkoutId, reason, cancellationToken) is not { Status: CheckoutCompletionStatus.Canceled })
            {
                return (false, hasClosed);
            }

            hasClosed = true;
        }

        return (true, hasClosed);
    }
}
