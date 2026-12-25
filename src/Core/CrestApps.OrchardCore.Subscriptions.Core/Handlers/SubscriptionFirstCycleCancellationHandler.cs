using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Cancels the unpaid first-cycle transaction of a subscription this site bills itself (Pay Later, a bank transfer) when the
/// subscription ends before that first payment.
/// </summary>
/// <remarks>
/// Canceling a subscription that waits for its first payment ends it at once, and the site or roles it was bought for are
/// given up. Its first transaction stayed payable, so a buyer who paid it afterwards paid for nothing, with nothing refunded.
/// A gateway's first invoice is voided by the gateway's own cancel, so only agreements billed here are handled.
/// </remarks>
public sealed class SubscriptionFirstCycleCancellationHandler : SubscriptionLifecycleHandlerBase
{
    private readonly ITransactionManager _transactionManager;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionFirstCycleCancellationHandler"/> class.
    /// </summary>
    /// <param name="transactionManager">The transactions, saved through the manager so their handlers learn of the cancellation.</param>
    /// <param name="providerResolver">The payment providers, which tell an agreement billed here from one a gateway bills.</param>
    /// <param name="clock">The clock.</param>
    public SubscriptionFirstCycleCancellationHandler(
        ITransactionManager transactionManager,
        ICheckoutPaymentProviderResolver providerResolver,
        IClock clock)
    {
        _transactionManager = transactionManager;
        _providerResolver = providerResolver;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override async Task ChangedAsync(SubscriptionLifecycleContext context)
    {
        if (context?.Subscription is not { } subscription ||
            !context.StatusChanged ||
            context.PreviousStatus != SubscriptionStatus.Incomplete ||
            subscription.Status is not (SubscriptionStatus.Canceled or SubscriptionStatus.Expired) ||
            string.IsNullOrEmpty(subscription.CheckoutSessionId) ||
            string.IsNullOrEmpty(subscription.ObligationId) ||
            !OfflineSubscriptionBilling.IsOffline(subscription, _providerResolver))
        {
            return;
        }

        var transaction = await _transactionManager.GetByObligationAsync(subscription.CheckoutSessionId, subscription.ObligationId);

        // Only a balance nothing was paid toward is canceled. A part payment is money staff have to settle by hand.
        if (transaction is null ||
            transaction.Status is not (TransactionStatus.Pending or TransactionStatus.Outstanding) ||
            transaction.AmountPaid > 0m ||
            transaction.Recurrence is { CycleNumber: > 1 })
        {
            return;
        }

        var now = _clock.UtcNow;

        transaction.Status = TransactionStatus.Canceled;
        transaction.AutoCollection = null;
        transaction.UpdatedUtc = now;
        transaction.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.Canceled,
            Message = "Canceled because the subscription it pays for ended before it was paid.",
            Reason = string.IsNullOrWhiteSpace(subscription.CancellationReason)
                ? "The subscription ended before its first payment."
                : subscription.CancellationReason,
        });

        await _transactionManager.UpdateAsync(transaction, data: null);
    }
}
