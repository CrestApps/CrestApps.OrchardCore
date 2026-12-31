using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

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

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderOpenCheckouts"/> class.
    /// </summary>
    /// <param name="payments">Lists every checkout the order was opened in.</param>
    /// <param name="checkouts">The checkouts, for the currency each one bills.</param>
    /// <param name="engine">Closes a checkout, and the payment its buyer opened in it.</param>
    public OrderOpenCheckouts(
        OrderPayments payments,
        ICheckoutSessionStore checkouts,
        ICheckoutEngine engine)
    {
        _payments = payments;
        _checkouts = checkouts;
        _engine = engine;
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
    /// <returns>Whether the draft can be changed, which it can't while a payment for it may still go through. And whether a checkout
    /// was closed, which can't be undone.</returns>
    public Task<(bool CanChange, bool HasClosed)> CloseAllAsync(Order draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return CloseAsync(draft, "The store changed the order.", exceptCurrency: null, cancellationToken);
    }

    /// <summary>
    /// Closes a checkout in a scope of its own, which commits only its own work. The caller's session goes on with what it read,
    /// also when what the checkout held meets somebody else's change.
    /// </summary>
    /// <param name="engine">The engine to close it with when there is no scope, such as in a test.</param>
    /// <param name="close">Closes the checkout.</param>
    internal static async Task<CheckoutCompletionResult> InOwnScopeAsync(ICheckoutEngine engine, Func<ICheckoutEngine, Task<CheckoutCompletionResult>> close)
    {
        if (ShellScope.Current is null)
        {
            return await close(engine);
        }

        CheckoutCompletionResult result = null;

        await ShellScope.UsingChildScopeAsync(async scope => result = await close(scope.ServiceProvider.GetRequiredService<ICheckoutEngine>()));

        return result;
    }

    // Returns whether none is left, and whether one was closed.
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

            if (await InOwnScopeAsync(_engine, engine => engine.CloseUnpaidAsync(checkoutId, reason, cancellationToken)) is not { Status: CheckoutCompletionStatus.Canceled })
            {
                return (false, hasClosed);
            }

            hasClosed = true;
        }

        return (true, hasClosed);
    }
}
