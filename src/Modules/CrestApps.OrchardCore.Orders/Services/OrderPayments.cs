using CrestApps.OrchardCore.Checkout;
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
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly IPaymentRefundStore _refundStore;
    private readonly ICheckoutPaymentProviderResolver _paymentProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderPayments"/> class.
    /// </summary>
    /// <param name="attemptStore">The payment attempts, for what each payment confirmed.</param>
    /// <param name="refundStore">The refunds recorded against each payment.</param>
    /// <param name="paymentProviders">The payment providers, for which of them only promise a payment for later.</param>
    public OrderPayments(
        IPaymentAttemptStore attemptStore,
        IPaymentRefundStore refundStore,
        ICheckoutPaymentProviderResolver paymentProviders)
    {
        _attemptStore = attemptStore;
        _refundStore = refundStore;
        _paymentProviders = paymentProviders;
    }

    /// <summary>
    /// Returns the payment provider a payment was taken with, or <see langword="null"/> when it is no longer there.
    /// </summary>
    /// <param name="providerKey">The provider's key.</param>
    public ICheckoutPaymentProvider GetProvider(string providerKey)
        => _paymentProviders.GetProvider(providerKey);

    /// <summary>
    /// Returns whether the order's checkout has a payment on its way: taken, but not cleared or failed yet.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> HasPaymentInFlightAsync(Order order, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(order.CheckoutSessionId) &&
            (await _attemptStore.GetBySessionAsync(order.CheckoutSessionId, cancellationToken) ?? []).Any(attempt => attempt.IsInFlight());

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
