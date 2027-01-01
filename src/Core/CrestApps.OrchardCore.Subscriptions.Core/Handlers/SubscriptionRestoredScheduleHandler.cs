using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Starts the invoices of an agreement this site bills itself (Pay Later, a bank transfer) again when the agreement is
/// restored after it expired, or resumed after it was paused.
/// </summary>
/// <remarks>
/// The renewal sweep stops the schedule of an expired agreement for good. A restored one would then keep what it grants
/// and never be invoiced again. It only holds the schedule of a paused one. Either would then invoice every period that
/// passed while the agreement was off, so the schedule goes on from the day it was resumed.
/// </remarks>
public sealed class SubscriptionRestoredScheduleHandler : SubscriptionLifecycleHandlerBase
{
    private readonly ITransactionStore _transactionStore;
    private readonly ITransactionManager _transactionManager;
    private readonly ISubscriptionManager _subscriptionManager;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionRestoredScheduleHandler"/> class.
    /// </summary>
    /// <param name="transactionStore">The transactions, read by their checkout.</param>
    /// <param name="transactionManager">The transactions, saved through the manager so their handlers learn of the change.</param>
    /// <param name="subscriptionManager">The subscriptions, saved when one follows a cycle invoiced before it was restored.</param>
    /// <param name="providerResolver">The payment providers, which tell an agreement billed here from one a gateway bills.</param>
    /// <param name="clock">The clock.</param>
    public SubscriptionRestoredScheduleHandler(
        ITransactionStore transactionStore,
        ITransactionManager transactionManager,
        ISubscriptionManager subscriptionManager,
        ICheckoutPaymentProviderResolver providerResolver,
        IClock clock)
    {
        _transactionStore = transactionStore;
        _transactionManager = transactionManager;
        _subscriptionManager = subscriptionManager;
        _providerResolver = providerResolver;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override async Task ChangedAsync(SubscriptionLifecycleContext context)
    {
        if (context?.Subscription is not { Status: SubscriptionStatus.Active or SubscriptionStatus.Trialing } subscription ||
            context.PreviousStatus is not (SubscriptionStatus.Expired or SubscriptionStatus.Paused) ||
            string.IsNullOrEmpty(subscription.CheckoutSessionId) ||
            !OfflineSubscriptionBilling.IsOffline(subscription, _providerResolver))
        {
            return;
        }

        var now = _clock.UtcNow;
        var paused = context.PreviousStatus == SubscriptionStatus.Paused;

        // A period still running was paid for before the pause and keeps its end. One that ended was moved by the lifecycle
        // service to the moment the agreement was resumed.
        if (paused && subscription.CurrentPeriodEndUtc > now)
        {
            return;
        }

        // Each cycle is invoiced from the one before it, so only the latest carries the schedule on.
        var latest = (await _transactionStore.GetByCheckoutSessionAsync(subscription.CheckoutSessionId))
            .Where(transaction => transaction.Recurrence is not null && SubscriptionTransactionRenewalFilter.Bills(subscription, transaction))
            .MaxBy(transaction => transaction.Recurrence.CycleNumber);

        if (latest is not { Recurrence: { NextCycleCreated: false } recurrence } || (paused && recurrence.Canceled))
        {
            return;
        }

        if (FollowInvoicedCycle(subscription, recurrence, now))
        {
            await _subscriptionManager.UpdateAsync(subscription);
        }

        var skipped = subscription.CurrentPeriodEndUtc <= now && SkipTimeOff(subscription, latest);

        if (!skipped && !recurrence.Canceled)
        {
            return;
        }

        recurrence.Canceled = false;
        latest.UpdatedUtc = now;
        latest.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.Note,
            Message = (paused, skipped) switch
            {
                (true, _) => "The agreement this balance belongs to was resumed. The time it was paused is not invoiced; its next billing period starts on this day.",
                (false, true) => "The agreement this balance belongs to was restored. The time it was expired is not invoiced; its next billing period starts on this day.",
                _ => "The agreement this balance belongs to was restored, so its next billing periods are invoiced again.",
            },
        });

        await _transactionManager.UpdateAsync(latest, data: null);
    }

    // A past-due agreement is still invoiced but doesn't advance, so an invoice made during its grace period bills a cycle it
    // hasn't counted. Counting on from the older cycle would run a fixed term one cycle past what was invoiced, and give a
    // period already invoiced a second start. Returns whether the agreement changed.
    private static bool FollowInvoicedCycle(Subscription subscription, TransactionRecurrence recurrence, DateTime now)
    {
        // The first cycle after a trial is recorded when the agreement is bought and counted only when the trial ends.
        if (subscription.CyclesBilled >= recurrence.CycleNumber || recurrence.CycleNumber == 1)
        {
            return false;
        }

        subscription.CyclesBilled = recurrence.CycleNumber;
        subscription.CurrentPeriodStartUtc = recurrence.PeriodStartUtc;

        if (recurrence.PeriodEndUtc > now)
        {
            subscription.CurrentPeriodEndUtc = recurrence.PeriodEndUtc;
            subscription.NextBillingUtc = recurrence.PeriodEndUtc;

            // The lifecycle service, which doesn't see the invoices, recorded that the next period starts at once.
            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = now,
                Type = SubscriptionEventType.Changed,
                Message = "The current billing period was already invoiced, so the next one starts when it ends.",
            });
        }

        return true;
    }

    // Whether something is still to be paid, the way the overdue sweep reads it.
    private static bool IsOwed(Transaction transaction)
        => transaction.OutstandingAmount > 0m && TransactionStateMachine.IsCollectable(transaction.Status);

    // Starts the next period the day the agreement was resumed. Returns whether anything moved.
    private static bool SkipTimeOff(Subscription subscription, Transaction latest)
    {
        var recurrence = latest.Recurrence;
        var resumedUtc = subscription.CurrentPeriodEndUtc;

        // A trial's first cycle is recorded when it is bought, for the period after the trial. When the trial ended while the
        // agreement was off, that is the period that starts now. A balance still owed, in part or in full, falls due as long
        // after its start as before, and can fall overdue again.
        if (subscription.CyclesBilled == 0 && recurrence.CycleNumber == 1)
        {
            if (recurrence.PeriodStartUtc >= resumedUtc)
            {
                return false;
            }

            if (IsOwed(latest) && latest.DueUtc is { } dueUtc)
            {
                latest.DueUtc = dueUtc + (resumedUtc - recurrence.PeriodStartUtc);
                latest.BecameOverdueUtc = null;
            }

            recurrence.PeriodStartUtc = resumedUtc;
            recurrence.PeriodEndUtc = recurrence.Advance(resumedUtc);

            return true;
        }

        if ((recurrence.NextPeriodStartUtc ?? recurrence.PeriodEndUtc) >= resumedUtc)
        {
            return false;
        }

        // The period this balance covers stays as it was billed: its invoice prints it.
        recurrence.NextPeriodStartUtc = resumedUtc;

        return true;
    }
}
