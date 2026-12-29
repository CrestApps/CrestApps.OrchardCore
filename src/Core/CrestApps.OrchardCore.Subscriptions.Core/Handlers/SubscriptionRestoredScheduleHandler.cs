using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Starts the invoices of an agreement this site bills itself (Pay Later, a bank transfer) again when the agreement is
/// restored after it expired.
/// </summary>
/// <remarks>
/// The renewal sweep stops the schedule of an expired agreement for good. A restored one would then keep what it grants
/// and never be invoiced again.
/// </remarks>
public sealed class SubscriptionRestoredScheduleHandler : SubscriptionLifecycleHandlerBase
{
    private readonly ITransactionStore _transactionStore;
    private readonly ITransactionManager _transactionManager;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionRestoredScheduleHandler"/> class.
    /// </summary>
    /// <param name="transactionStore">The transactions, read by their checkout.</param>
    /// <param name="transactionManager">The transactions, saved through the manager so their handlers learn of the change.</param>
    /// <param name="providerResolver">The payment providers, which tell an agreement billed here from one a gateway bills.</param>
    /// <param name="clock">The clock.</param>
    public SubscriptionRestoredScheduleHandler(
        ITransactionStore transactionStore,
        ITransactionManager transactionManager,
        ICheckoutPaymentProviderResolver providerResolver,
        IClock clock)
    {
        _transactionStore = transactionStore;
        _transactionManager = transactionManager;
        _providerResolver = providerResolver;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override async Task ChangedAsync(SubscriptionLifecycleContext context)
    {
        if (context?.Subscription is not { Status: SubscriptionStatus.Active } subscription ||
            context.PreviousStatus != SubscriptionStatus.Expired ||
            string.IsNullOrEmpty(subscription.CheckoutSessionId) ||
            !OfflineSubscriptionBilling.IsOffline(subscription, _providerResolver))
        {
            return;
        }

        // Each cycle is invoiced from the one before it, so only the latest carries the schedule on.
        var latest = (await _transactionStore.GetByCheckoutSessionAsync(subscription.CheckoutSessionId))
            .Where(transaction => transaction.Recurrence is not null && SubscriptionTransactionRenewalFilter.Bills(subscription, transaction))
            .MaxBy(transaction => transaction.Recurrence.CycleNumber);

        if (latest is not { Recurrence: { Canceled: true, NextCycleCreated: false } })
        {
            return;
        }

        var now = _clock.UtcNow;

        latest.Recurrence.Canceled = false;
        latest.UpdatedUtc = now;
        latest.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.Note,
            Message = "The agreement this balance belongs to was restored, so its next billing periods are invoiced again.",
        });

        await _transactionManager.UpdateAsync(latest, data: null);
    }
}
