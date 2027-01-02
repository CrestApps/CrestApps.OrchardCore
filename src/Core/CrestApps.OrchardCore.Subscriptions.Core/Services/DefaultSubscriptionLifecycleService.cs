using CrestApps.Core.Support;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Telemetry;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The default <see cref="ISubscriptionLifecycleService"/>.
/// </summary>
/// <remarks>
/// Every method here takes a distributed lock on the one subscription it changes, re-reads it inside the
/// lock, and refuses transitions that would be wrong rather than applying them. That matters because the
/// callers genuinely do race: a Stripe webhook, the nightly renewal sweep, an operator in the admin, and the
/// customer in their portal can all arrive within the same second.
/// </remarks>
public sealed class DefaultSubscriptionLifecycleService : ISubscriptionLifecycleService
{
    private readonly ISubscriptionManager _subscriptionManager;
    private readonly IDistributedLock _distributedLock;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IEnumerable<ISubscriptionLifecycleHandler> _handlers;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultSubscriptionLifecycleService"/> class.
    /// </summary>
    /// <param name="subscriptionManager">The subscription manager.</param>
    /// <param name="distributedLock">The lock used to serialize transitions of one subscription.</param>
    /// <param name="siteService">The site service used to read the dunning settings.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="handlers">The handlers notified after a transition.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="providerResolver">The payment providers, which tell an agreement billed here from one a gateway bills.</param>
    public DefaultSubscriptionLifecycleService(
        ISubscriptionManager subscriptionManager,
        IDistributedLock distributedLock,
        ISiteService siteService,
        IClock clock,
        IEnumerable<ISubscriptionLifecycleHandler> handlers,
        ILogger<DefaultSubscriptionLifecycleService> logger,
        ICheckoutPaymentProviderResolver providerResolver)
    {
        _providerResolver = providerResolver;
        _subscriptionManager = subscriptionManager;
        _distributedLock = distributedLock;
        _siteService = siteService;
        _clock = clock;
        _handlers = handlers;
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task<Subscription> RecordRenewalAsync(string subscriptionId, DateTime periodStartUtc, SubscriptionRenewalContext context = null, CancellationToken cancellationToken = default)
    {
        SubscriptionPlanChanged planChanged = null;

        return MutateAsync(SubscriptionsTelemetry.OperationRenew, subscriptionId, subscription =>
        {
            // A webhook and the renewal sweep both report the same cycle. Advancing on the second report
            // would move the customer a whole period ahead and skip a payment.
            if (subscription.CurrentPeriodStartUtc >= periodStartUtc && subscription.CyclesBilled > 0)
            {
                return SubscriptionTransition.NoChange;
            }

            // Money that arrives after the grace period ended brings back an agreement nobody canceled: the subscriber paid, so
            // they get what they paid for. Only a payment does; the sweep that advances an offline agreement names no amount.
            var isPaidLate = context?.AmountPaid > 0m && SubscriptionTransitionRules.EndedUnpaid(subscription);

            if (subscription.Status is SubscriptionStatus.Expired or SubscriptionStatus.Canceled && _clock.UtcNow > subscription.CurrentPeriodEndUtc && !isPaidLate)
            {
                // The agreement is over. Recording another cycle against it would resurrect a subscription
                // the customer already left.
                return SubscriptionTransition.NoChange;
            }

            var now = _clock.UtcNow;

            // The period that starts is the first of the plan the subscriber changed to.
            if (SubscriptionPlanChanges.IsDue(subscription, periodStartUtc))
            {
                planChanged = SubscriptionPlanChanges.Complete(subscription, now);
            }

            subscription.CyclesBilled++;
            subscription.CurrentPeriodStartUtc = periodStartUtc;
            subscription.CurrentPeriodEndUtc = context?.PeriodEndUtc ?? subscription.Advance(periodStartUtc);
            subscription.PastDueSinceUtc = null;
            subscription.GraceEndsUtc = null;
            subscription.Status = SubscriptionStatus.Active;

            var reachedLimit = SubscriptionTransitionRules.ReachedCycleLimit(subscription);

            // An agreement that reached its agreed number of cycles, or one the customer already asked to
            // end, must stop scheduling a next bill even though this cycle succeeded.
            subscription.NextBillingUtc = reachedLimit || subscription.CancelAtPeriodEnd
                ? null
                : subscription.CurrentPeriodEndUtc;

            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = now,
                Type = SubscriptionEventType.Renewed,
                Source = context?.Source,
                Message = $"Cycle {subscription.CyclesBilled} was billed for the period starting {periodStartUtc:u}.",
            });

            return SubscriptionTransition.Changed;
        }, cancellationToken, getPlanChanged: () => planChanged);
    }

    /// <inheritdoc/>
    public Task<Subscription> MarkPastDueAsync(string subscriptionId, string reason, CancellationToken cancellationToken = default)
        => MutateAsync(SubscriptionsTelemetry.OperationPastDue, subscriptionId, async subscription =>
        {
            if (subscription.Status is SubscriptionStatus.Expired or SubscriptionStatus.Canceled)
            {
                return SubscriptionTransition.NoChange;
            }

            // A second failure inside the same dunning window must not restart the grace clock, or a
            // customer whose card keeps failing would keep access indefinitely.
            if (subscription.Status == SubscriptionStatus.PastDue && subscription.PastDueSinceUtc.HasValue)
            {
                return SubscriptionTransition.NoChange;
            }

            var now = _clock.UtcNow;

            subscription.Status = SubscriptionStatus.PastDue;
            subscription.PastDueSinceUtc = now;
            subscription.GraceEndsUtc = await GetGraceEndAsync(now);

            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = now,
                Type = SubscriptionEventType.PaymentFailed,
                Message = reason,
            });

            return SubscriptionTransition.Changed;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Subscription> CancelAsync(string subscriptionId, bool atPeriodEnd, string reason, string source = null, CancellationToken cancellationToken = default)
        => MutateAsync(SubscriptionsTelemetry.OperationCancel, subscriptionId, async subscription =>
        {
            if (subscription.Status is SubscriptionStatus.Expired)
            {
                return SubscriptionTransition.NoChange;
            }

            if (subscription.Status == SubscriptionStatus.Canceled && subscription.CancelAtPeriodEnd == atPeriodEnd)
            {
                return SubscriptionTransition.NoChange;
            }

            var now = _clock.UtcNow;

            // A suspended agreement has no access left to run to. Canceling it "at period end" made it current again
            // until then, which gave the subscriber back, by pressing Cancel, everything an operator had suspended. One still
            // waiting for its first payment was never paid for, so it has no paid period either, and canceling it at period
            // end handed over a whole cycle unpaid.
            if (subscription.Status is SubscriptionStatus.Paused or SubscriptionStatus.Incomplete)
            {
                atPeriodEnd = false;
            }

            // A past-due agreement is current only through its grace window; the period it has not paid for is not its to
            // run to. One a provider sync made past due before any failed payment was recorded here has no grace end yet, so
            // its grace window is counted from when it became past due, or from now.
            if (atPeriodEnd && subscription.Status == SubscriptionStatus.PastDue)
            {
                var graceEnds = subscription.GraceEndsUtc ?? await GetGraceEndAsync(subscription.PastDueSinceUtc ?? now);

                if (graceEnds < subscription.CurrentPeriodEndUtc)
                {
                    subscription.CurrentPeriodEndUtc = graceEnds < now ? now : graceEnds;
                }
            }

            subscription.Status = SubscriptionStatus.Canceled;
            subscription.CancelAtPeriodEnd = atPeriodEnd;
            DropWaitingPlanChange(subscription);
            subscription.CanceledUtc = now;
            subscription.CancellationReason = reason;

            // Nothing more will be billed either way. What differs is how long access lasts, and that is
            // decided by the period end, not by the status.
            subscription.NextBillingUtc = null;

            if (!atPeriodEnd)
            {
                subscription.CurrentPeriodEndUtc = now;
            }

            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = now,
                Type = SubscriptionEventType.Canceled,
                Source = source,
                Message = atPeriodEnd
                    ? $"Canceled; access runs to {subscription.CurrentPeriodEndUtc:u}. {reason}".Trim()
                    : $"Canceled immediately. {reason}".Trim(),
            });

            return SubscriptionTransition.Changed;
        }, cancellationToken, source);

    /// <inheritdoc/>
    public Task<Subscription> ResumeAsync(string subscriptionId, CancellationToken cancellationToken = default)
        => MutateAsync(SubscriptionsTelemetry.OperationResume, subscriptionId, subscription =>
        {
            var now = _clock.UtcNow;

            // The first payment of one that waits for it resumes it too.
            if (subscription.Status != SubscriptionStatus.Incomplete && !SubscriptionTransitionRules.CanResume(subscription, _providerResolver, now))
            {
                return SubscriptionTransition.NoChange;
            }

            // One bought with a promise to pay starts when its first payment arrives, and its first period starts then too:
            // the period set when it was made may be mostly or wholly over by the time a buyer on payment terms pays for it.
            if (subscription.Status == SubscriptionStatus.Incomplete)
            {
                subscription.Status = SubscriptionStatus.Active;
                subscription.CurrentPeriodStartUtc = now;
                subscription.CurrentPeriodEndUtc = subscription.Advance(now);
                subscription.NextBillingUtc = subscription.CancelAtPeriodEnd || subscription.BillingCycleLimit == 1
                    ? null
                    : subscription.CurrentPeriodEndUtc;
                subscription.Events.Add(new SubscriptionEvent
                {
                    CreatedUtc = now,
                    Type = SubscriptionEventType.Resumed,
                    Message = "The first payment was received, so the subscription is active.",
                });

                return SubscriptionTransition.Changed;
            }

            // Expiring cut the period short. The whole period was invoiced, so the agreement gets what is left of it.
            if (subscription.Status == SubscriptionStatus.Expired)
            {
                subscription.CurrentPeriodEndUtc = SubscriptionTransitionRules.GetFullPeriodEnd(subscription);
            }

            // Pausing says no payments are taken until it is resumed, and this site invoices an agreement it bills itself
            // from the end of one period to the next. Left at a period that ended during the pause, resuming only put off the
            // invoices of every paused period. An expired agreement granted nothing until it was restored, so the time it was
            // off isn't billed either. The next period starts now instead, and the renewal sweep counts and bills it.
            var wasExpired = subscription.Status == SubscriptionStatus.Expired;
            var skipsTimeOff = (wasExpired || subscription.Status == SubscriptionStatus.Paused) &&
                !subscription.CancelAtPeriodEnd &&
                !SubscriptionTransitionRules.ReachedCycleLimit(subscription) &&
                subscription.CurrentPeriodEndUtc < now &&
                OfflineSubscriptionBilling.IsOffline(subscription, _providerResolver);

            if (skipsTimeOff)
            {
                subscription.CurrentPeriodEndUtc = now;
            }

            // A trial that still runs goes on: nothing was billed yet, and its first cycle starts when it ends.
            var inTrial = SubscriptionTransitionRules.IsInTrial(subscription, now);

            subscription.Status = inTrial ? SubscriptionStatus.Trialing : SubscriptionStatus.Active;
            subscription.PastDueSinceUtc = null;
            subscription.GraceEndsUtc = null;
            subscription.NextBillingUtc = subscription.CancelAtPeriodEnd ? null : subscription.CurrentPeriodEndUtc;

            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = now,
                Type = SubscriptionEventType.Resumed,
                Message = skipsTimeOff
                    ? $"The subscription was returned to active. The time it was {(wasExpired ? "expired" : "paused")} is not billed; its next billing period starts now."
                    : inTrial ? "The subscription was returned to its trial." : "The subscription was returned to active.",
            });

            return SubscriptionTransition.Changed;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Subscription> PauseAsync(string subscriptionId, string reason, CancellationToken cancellationToken = default)
        => MutateAsync(SubscriptionsTelemetry.OperationPause, subscriptionId, subscription =>
        {
            // One waiting for its first payment has nothing to suspend, and pausing it turned it into one Resume starts: the
            // plan then granted what it grants without the payment.
            if (subscription.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired or SubscriptionStatus.Paused or SubscriptionStatus.Incomplete)
            {
                return SubscriptionTransition.NoChange;
            }

            var now = _clock.UtcNow;

            subscription.Status = SubscriptionStatus.Paused;
            subscription.NextBillingUtc = null;

            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = now,
                Type = SubscriptionEventType.Paused,
                Message = reason,
            });

            return SubscriptionTransition.Changed;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Subscription> ExpireAsync(string subscriptionId, string reason, CancellationToken cancellationToken = default)
        => ExpireAsync(subscriptionId, reason, source: null, cancellationToken);

    /// <inheritdoc/>
    public Task<Subscription> ExpireAsync(string subscriptionId, string reason, string source, CancellationToken cancellationToken = default)
        => MutateAsync(SubscriptionsTelemetry.OperationExpire, subscriptionId, subscription =>
        {
            if (subscription.Status == SubscriptionStatus.Expired)
            {
                return SubscriptionTransition.NoChange;
            }

            var now = _clock.UtcNow;

            subscription.Status = SubscriptionStatus.Expired;
            subscription.NextBillingUtc = null;
            DropWaitingPlanChange(subscription);
            subscription.GraceEndsUtc = null;

            if (subscription.CurrentPeriodEndUtc > now)
            {
                subscription.CurrentPeriodEndUtc = now;
            }

            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = now,
                Type = SubscriptionEventType.Expired,
                Source = source,
                Message = reason,
            });

            return SubscriptionTransition.Changed;
        }, cancellationToken, source);

    /// <inheritdoc/>
    public Task<Subscription> SyncFromProviderAsync(string subscriptionId, SubscriptionProviderSyncContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return MutateAsync(SubscriptionsTelemetry.OperationSync, subscriptionId, subscription =>
        {
            var changed = false;

            // A subscription canceled here keeps the end its cancellation gave it. A past-due one canceled at period end runs
            // only to its grace end, while the gateway, asked to cancel at its own period end, reports the whole unpaid cycle:
            // taking that date made it current, sold site and roles included, for a cycle nobody paid for. The provider may
            // still end it sooner.
            var keepsLocalEnd = subscription.Status == SubscriptionStatus.Canceled &&
                context.CurrentPeriodEndUtc > subscription.CurrentPeriodEndUtc;

            if (context.CurrentPeriodEndUtc.HasValue && context.CurrentPeriodEndUtc.Value != subscription.CurrentPeriodEndUtc && !keepsLocalEnd)
            {
                subscription.CurrentPeriodEndUtc = context.CurrentPeriodEndUtc.Value;

                if (subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing && !subscription.CancelAtPeriodEnd)
                {
                    subscription.NextBillingUtc = context.CurrentPeriodEndUtc.Value;
                }

                changed = true;
            }

            if (context.CancelAtPeriodEnd.HasValue && context.CancelAtPeriodEnd.Value != subscription.CancelAtPeriodEnd)
            {
                subscription.CancelAtPeriodEnd = context.CancelAtPeriodEnd.Value;

                if (context.CancelAtPeriodEnd.Value)
                {
                    subscription.NextBillingUtc = null;
                }

                changed = true;
            }

            // A change of plan that waits for the end of the paid period can have the gateway call the rest of that period a
            // trial. The subscriber has paid for it, so here it is active.
            var reported = context.Status == SubscriptionStatus.Trialing && subscription.CyclesBilled > 0 ? SubscriptionStatus.Active : context.Status;

            if (reported.HasValue && reported.Value != subscription.Status)
            {
                // The provider is what actually bills, so its status wins — except where this site has made
                // a decision the provider has no way to express.
                //
                // A cancellation that has not reached the provider yet is one: reviving it here would start
                // billing a customer who already left. A suspension is the other, and it is easier to miss,
                // because a gateway that suspends collection still reports the agreement as active. Letting
                // that answer win would quietly resume a suspension the operator asked for, the moment any
                // unrelated change arrived.
                var localDecision = subscription.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Paused;
                var providerEnded = reported.Value is SubscriptionStatus.Canceled or SubscriptionStatus.Expired;

                if (!localDecision || providerEnded)
                {
                    subscription.Status = reported.Value;
                    changed = true;

                    // Current again at the provider means the renewal was paid. Left behind, the dates of this failure made the
                    // next one start with a grace period that was over.
                    if (subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing)
                    {
                        subscription.PastDueSinceUtc = null;
                        subscription.GraceEndsUtc = null;
                    }
                }
            }

            if (!changed)
            {
                return SubscriptionTransition.NoChange;
            }

            subscription.Events.Add(new SubscriptionEvent
            {
                CreatedUtc = _clock.UtcNow,
                Type = SubscriptionEventType.Changed,
                Source = context.Source,
                Message = "The subscription was synchronized with the payment provider.",
            });

            return SubscriptionTransition.Changed;
        }, cancellationToken, context.Source);
    }

    // Nothing is billed anymore, so there is nothing left to change. One the payment provider is being asked about stays, so
    // its answer is still recorded.
    private static void DropWaitingPlanChange(Subscription subscription)
    {
        if (subscription.PlanChange is { State: SubscriptionPlanChangeState.Scheduled })
        {
            subscription.PlanChange = null;
        }
    }

    private async Task<DateTime> GetGraceEndAsync(DateTime pastDueSinceUtc)
    {
        var settings = await _siteService.GetSettingsAsync<SubscriptionSettings>();

        return pastDueSinceUtc.AddDays(Math.Max(0, settings.DunningGraceDays));
    }

    private Task<Subscription> MutateAsync(string operation, string subscriptionId, Func<Subscription, SubscriptionTransition> mutate, CancellationToken cancellationToken, string source = null, Func<SubscriptionPlanChanged> getPlanChanged = null)
        => MutateAsync(operation, subscriptionId, subscription => Task.FromResult(mutate(subscription)), cancellationToken, source, getPlanChanged);

    private async Task<Subscription> MutateAsync(string operation, string subscriptionId, Func<Subscription, Task<SubscriptionTransition>> mutate, CancellationToken cancellationToken, string source = null, Func<SubscriptionPlanChanged> getPlanChanged = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(subscriptionId);

        using var activity = SubscriptionsTelemetry.StartTransition(operation, subscriptionId);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(SubscriptionLocks.GetKey(subscriptionId), SubscriptionLocks.Timeout, SubscriptionLocks.Expiration);

        if (!locked)
        {
            SubscriptionsTelemetry.RecordTransition(operation, SubscriptionsTelemetry.ResultBusy);
            activity?.SetTag(CrestAppsOrchardCoreTelemetry.ResultTag, SubscriptionsTelemetry.ResultBusy);

            // Another node is applying a transition to this very subscription. Returning what is stored is
            // safer than applying a second transition on top of a half-finished one.
            _logger.LogWarning("Could not acquire the lock for subscription '{SubscriptionId}'; the transition was skipped.", subscriptionId.SanitizeLogValue());

            return await _subscriptionManager.FindByIdAsync(subscriptionId, cancellationToken);
        }

        await using var _ = locker;

        // Re-read inside the lock: whatever the caller saw may already be stale.
        var subscription = await _subscriptionManager.FindByIdAsync(subscriptionId, cancellationToken);

        if (subscription is null)
        {
            SubscriptionsTelemetry.RecordTransition(operation, SubscriptionsTelemetry.ResultNotFound);
            activity?.SetTag(CrestAppsOrchardCoreTelemetry.ResultTag, SubscriptionsTelemetry.ResultNotFound);

            return null;
        }

        var before = subscription.Status;

        if (await mutate(subscription) == SubscriptionTransition.NoChange)
        {
            SubscriptionsTelemetry.RecordTransition(operation, SubscriptionsTelemetry.ResultNoChange);
            activity?.SetTag(CrestAppsOrchardCoreTelemetry.ResultTag, SubscriptionsTelemetry.ResultNoChange);

            return subscription;
        }

        await _subscriptionManager.UpdateAsync(subscription, cancellationToken: cancellationToken);

        // Counted once the change is handed to the session, before the scope commits: a transition whose commit later
        // fails or is rolled back is still counted.
        SubscriptionsTelemetry.RecordTransition(operation, SubscriptionsTelemetry.ResultChanged, before, subscription.Status);
        activity?.SetTag(CrestAppsOrchardCoreTelemetry.ResultTag, SubscriptionsTelemetry.ResultChanged);

        await _handlers.InvokeAsync(
            (handler, context) => handler.ChangedAsync(context),
            new SubscriptionLifecycleContext(subscription, before, source) { PlanChanged = getPlanChanged?.Invoke() },
            _logger);

        return subscription;
    }

    private enum SubscriptionTransition
    {
        NoChange,
        Changed,
    }
}
