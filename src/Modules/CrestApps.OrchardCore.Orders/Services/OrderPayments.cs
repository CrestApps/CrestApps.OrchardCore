using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using CrestApps.OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// The payments an order's checkout took, and the refunds recorded against them, as the order's refunds read them.
/// </summary>
public sealed class OrderPayments
{
    private const int CheckoutPageSize = 50;

    private readonly IPaymentAttemptStore _attemptStore;
    private readonly IPaymentRefundStore _refundStore;
    private readonly ICheckoutPaymentProviderResolver _paymentProviders;
    private readonly ICheckoutSessionStore _checkouts;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderPayments"/> class.
    /// </summary>
    /// <param name="attemptStore">The payment attempts, for what each payment confirmed.</param>
    /// <param name="refundStore">The refunds recorded against each payment.</param>
    /// <param name="paymentProviders">The payment providers, for which of them only promise a payment for later.</param>
    /// <param name="checkouts">The checkouts, for every one an order was opened in.</param>
    public OrderPayments(
        IPaymentAttemptStore attemptStore,
        IPaymentRefundStore refundStore,
        ICheckoutPaymentProviderResolver paymentProviders,
        ICheckoutSessionStore checkouts)
    {
        _attemptStore = attemptStore;
        _refundStore = refundStore;
        _paymentProviders = paymentProviders;
        _checkouts = checkouts;
    }

    /// <summary>
    /// Returns the payment provider a payment was taken with, or <see langword="null"/> when it is no longer there.
    /// </summary>
    /// <param name="providerKey">The provider's key.</param>
    public ICheckoutPaymentProvider GetProvider(string providerKey)
        => _paymentProviders.GetProvider(providerKey);

    /// <summary>
    /// Returns whether a checkout of the order has a payment on its way: taken, but not cleared or failed yet.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> HasPaymentInFlightAsync(Order order, CancellationToken cancellationToken)
    {
        foreach (var checkout in await GetCheckoutsAsync(order, cancellationToken))
        {
            if ((await _attemptStore.GetBySessionAsync(checkout.SessionId, cancellationToken) ?? []).Any(attempt => attempt.IsInFlight()))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the checkouts of the order that aren't finished. Each time its pay link is opened on another device starts one,
    /// and the order names only the newest.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ids of the checkouts.</returns>
    public async Task<IReadOnlyList<string>> GetOpenCheckoutsAsync(Order order, CancellationToken cancellationToken)
        => [.. (await GetCheckoutsAsync(order, cancellationToken))
            .Where(checkout => checkout.Status is null or CheckoutSessionStatus.Pending or CheckoutSessionStatus.AwaitingProvider or CheckoutSessionStatus.PaymentPending)
            .Select(checkout => checkout.SessionId)];

    private async Task<List<(string SessionId, CheckoutSessionStatus? Status)>> GetCheckoutsAsync(Order order, CancellationToken cancellationToken)
    {
        var checkouts = new List<(string SessionId, CheckoutSessionStatus? Status)>();
        IReadOnlyList<CheckoutSession> page;

        do
        {
            page = await _checkouts.ListByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, checkouts.Count, CheckoutPageSize, cancellationToken);
            checkouts.AddRange(page.Select(checkout => (checkout.SessionId, (CheckoutSessionStatus?)checkout.Status)));
        }
        while (page.Count == CheckoutPageSize);

        // The one the order names counts even when it isn't stored as the order's.
        if (!string.IsNullOrEmpty(order.CheckoutSessionId) && !checkouts.Exists(checkout => checkout.SessionId == order.CheckoutSessionId))
        {
            checkouts.Add((order.CheckoutSessionId, null));
        }

        return checkouts;
    }

    /// <summary>
    /// Returns the refunds recorded against a payment.
    /// </summary>
    /// <param name="transactionId">The payment's transaction id at its provider.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<IEnumerable<PaymentRefund>> GetRefundsAsync(string transactionId, CancellationToken cancellationToken)
        => _refundStore.GetByOriginalTransactionAsync(transactionId, cancellationToken);

    /// <summary>
    /// Returns the checkout's confirmed payments that moved money, newest first, with what each can still give back. A
    /// payment promised for later (Pay Later) moved nothing; its money is on the order's transaction.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<List<(PaymentAttempt Attempt, decimal Remaining)>> GetRefundablePaymentsAsync(Order order, CancellationToken cancellationToken)
    {
        var payments = new List<(PaymentAttempt, decimal)>();

        if (string.IsNullOrEmpty(order.CheckoutSessionId))
        {
            return payments;
        }

        foreach (var attempt in (await _attemptStore.GetBySessionAsync(order.CheckoutSessionId, cancellationToken)).OrderByDescending(attempt => attempt.CreatedUtc))
        {
            if (attempt.State != PaymentAttemptState.Succeeded ||
                string.IsNullOrEmpty(attempt.TransactionId) ||
                _paymentProviders.GetProvider(attempt.ProviderKey)?.Capabilities?.DefersPayment == true)
            {
                continue;
            }

            var refunded = (await _refundStore.GetByOriginalTransactionAsync(attempt.TransactionId, cancellationToken))
                .Where(refund => refund.Status is not (RefundStatus.Failed or RefundStatus.Canceled))
                .Sum(refund => refund.RefundGrossAmount);

            var remaining = Money.Round(attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount - refunded, attempt.Currency);

            if (remaining > 0m)
            {
                payments.Add((attempt, remaining));
            }
        }

        return payments;
    }
}
