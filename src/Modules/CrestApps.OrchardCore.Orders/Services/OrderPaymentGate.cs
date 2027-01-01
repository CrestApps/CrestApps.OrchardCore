using CrestApps.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Refuses to take payment for an order that was already paid, or that another checkout is paying right now. An order without a
/// currency, or in another than the checkout bills, isn't charged either: its amounts would become the same number of it.
/// </summary>
/// <remarks>
/// An order's pay link opened on two devices, or in two tabs, starts two checkouts of the same order, and both could
/// take the money; the second checkout to complete found the order paid and kept its payment. The check runs under the
/// order's lock (<see cref="GetLockKey"/>), and a payment that passes leaves a <see cref="CheckoutPaymentHold"/> on the
/// order, committed before the lock is let go. The other checkout's payment is refused while the holder's payment may
/// still take the money, as <see cref="ICheckoutPaymentHoldService"/> decides.
/// </remarks>
public sealed class OrderPaymentGate : ICheckoutPaymentGate
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly IOrderStore _orderStore;
    private readonly ICheckoutPaymentHoldService _holds;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly OrderCurrencyService _currencies;
    private readonly OrderCurrencyIssues _issues;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderPaymentGate"/> class.
    /// </summary>
    /// <param name="orderStore">The order store.</param>
    /// <param name="holds">Tells whether another checkout's payment for the order may still take the money.</param>
    /// <param name="distributedLock">The lock each order is checked and held under.</param>
    /// <param name="session">The YesSql session the hold is committed with.</param>
    /// <param name="currencies">Tells whether a checkout bills the order in its currency.</param>
    /// <param name="issues">Lists for staff the orders that can't be paid for want of a currency.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OrderPaymentGate(
        IOrderStore orderStore,
        ICheckoutPaymentHoldService holds,
        IDistributedLock distributedLock,
        ISession session,
        OrderCurrencyService currencies,
        OrderCurrencyIssues issues,
        IStringLocalizer<OrderPaymentGate> stringLocalizer)
    {
        _orderStore = orderStore;
        _holds = holds;
        _distributedLock = distributedLock;
        _session = session;
        _currencies = currencies;
        _issues = issues;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns the key of the lock an order's payments are checked under.
    /// </summary>
    /// <param name="orderId">The order's id.</param>
    public static string GetLockKey(string orderId)
        => "ORDER_PAY_" + orderId;

    /// <inheritdoc/>
    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession session ||
            !string.Equals(session.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(session.ReferenceId))
        {
            return;
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(GetLockKey(session.ReferenceId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            context.Refuse(S["Another payment for this order is being made right now. Please try again in a moment."]);

            return;
        }

        await using (locker)
        {
            if (await FindPayableAsync(context, session, cancellationToken) is not { } order)
            {
                return;
            }

            if (await _holds.IsHeldByAnotherAsync(GetHold(order), session.SessionId, cancellationToken: cancellationToken))
            {
                context.Refuse(S["A payment for this order was already started on another page and may still go through. Finish it there, or open the order again in a few minutes."]);

                return;
            }

            // Asking may have canceled the holder's abandoned payment, which takes a moment at the provider and commits:
            // the session then forgets the order it loaded, and saving that copy would overwrite a payment or an edit
            // recorded meanwhile. The order is read and checked again, so what is held is the order as it is stored now.
            order = await FindPayableAsync(context, session, cancellationToken);

            if (order is null)
            {
                return;
            }

            order.Put(_holds.Take(GetHold(order), session.SessionId));

            await _orderStore.UpdateAsync(order, cancellationToken);

            // Committed while the lock is held, so the next checkout of this order sees the hold.
            await _session.SaveChangesAsync(cancellationToken);
        }
    }

    // Reads the order, and refuses the payment when it takes none, or when the checkout bills another currency than the order's.
    // An order that has none yet gets it here when it's on record: the update may not have reached it.
    private async Task<Order> FindPayableAsync(CheckoutPaymentBeginningContext context, CheckoutSession session, CancellationToken cancellationToken)
    {
        if (await FindUnpaidAsync(context, session.ReferenceId, cancellationToken) is not { } order)
        {
            return null;
        }

        await _currencies.EnsureAsync(order, cancellationToken);

        if (await _currencies.CanPayThroughAsync(order, session, cancellationToken))
        {
            return order;
        }

        await RefuseCurrencyAsync(context, order, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return null;
    }

    // Says what to do about an order that isn't charged for its currency, and lists one without a currency for staff.
    private async Task RefuseCurrencyAsync(CheckoutPaymentBeginningContext context, Order order, CancellationToken cancellationToken)
    {
        if (OrderChannels.IsCounterSale(order))
        {
            context.Refuse(S["The currency of this sale isn't known. Void it and ring it up again."]);

            return;
        }

        if (!OrderCurrencyService.IsOnHold(order))
        {
            context.RequiresNewCheckout = true;
            context.Refuse(order.Invoice is null
                ? S["This order is in {0}, and this page was opened before. Check out again to pay it.", order.Currency]
                : S["This order is in {0}, and this page was opened before. Open the order again to pay it.", order.Currency]);

            return;
        }

        // It gets its currency from a payment that is on its way in another checkout, so there is nothing for staff to do.
        if (await _currencies.IsBeingPaidAsync(order, cancellationToken))
        {
            context.Refuse(S["A payment for this order was already started on another page and may still go through. Finish it there, or open the order again in a few minutes."]);

            return;
        }

        // The buyer's own order is made again by a new checkout; one the store put together has to be checked by it.
        context.RequiresNewCheckout = order.Invoice is null;
        context.Refuse(order.Invoice is null
            ? S["This order can't be paid any more. Check out again."]
            : S["The store has to check this order before you can pay it. Contact the store, then open the order again."]);

        await _issues.ReportUnpayableLockedAsync(order, cancellationToken: cancellationToken);
    }

    // Reads the order, and refuses the payment when it is gone, already paid, or canceled for good.
    private async Task<Order> FindUnpaidAsync(CheckoutPaymentBeginningContext context, string orderId, CancellationToken cancellationToken)
    {
        var order = await _orderStore.FindByIdAsync(orderId, cancellationToken);

        if (order is null || order.Status == OrderStatus.Paid)
        {
            context.Refuse(S["This order was already paid. Open the order to see where it stands."]);

            return null;
        }

        // A payment page opened before the order was canceled stays open in the buyer's browser.
        if (OrderPayability.IsClosed(order))
        {
            context.Refuse(S["This order was canceled, so it can't be paid."]);

            return null;
        }

        return order;
    }

    private static CheckoutPaymentHold GetHold(Order order)
        => order.TryGet<CheckoutPaymentHold>(out var hold) ? hold : null;
}
