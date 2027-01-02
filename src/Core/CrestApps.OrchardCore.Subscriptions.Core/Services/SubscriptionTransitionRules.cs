using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Which changes a subscription will take in its current state: one rule for the lifecycle service, which refuses the
/// others, and for the pages that offer them.
/// </summary>
public static class SubscriptionTransitionRules
{
    /// <summary>
    /// Whether staff can bring <paramref name="subscription"/> back: a paused or past-due one, or an expired one this site
    /// bills that still has a period left to run or to bill.
    /// </summary>
    /// <remarks>
    /// An expired offline agreement can be restored, for example once its overdue invoice was paid after the grace window.
    /// One a gateway billed is not: the gateway owns that schedule, and an agreement active here that the gateway no longer
    /// bills would be access given away. Neither is one that billed every cycle it was sold for and whose last period is
    /// over: nothing is left to bill, so it would run on for free. One waiting for its first payment is started by that
    /// payment, never by a person.
    /// </remarks>
    /// <param name="subscription">The agreement.</param>
    /// <param name="providerResolver">The payment providers, which tell an agreement billed here from one a gateway bills.</param>
    /// <param name="utcNow">The current time.</param>
    /// <returns><see langword="true"/> when it can be resumed.</returns>
    public static bool CanResume(Subscription subscription, ICheckoutPaymentProviderResolver providerResolver, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return subscription.Status switch
        {
            SubscriptionStatus.PastDue or SubscriptionStatus.Paused => true,
            SubscriptionStatus.Expired => OfflineSubscriptionBilling.IsOffline(subscription, providerResolver) &&
                subscription.CanceledUtc is null &&
                !subscription.CancelAtPeriodEnd &&
                !(ReachedCycleLimit(subscription) && GetFullPeriodEnd(subscription) <= utcNow),
            _ => false,
        };
    }

    /// <summary>
    /// Whether an agreement is over only because a renewal was not paid in time. The subscriber didn't leave, so a payment
    /// brings it back.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns><see langword="true"/> when a payment brings it back.</returns>
    public static bool EndedUnpaid(Subscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return subscription.Status == SubscriptionStatus.Expired &&
            subscription.PastDueSinceUtc is not null &&
            subscription.CanceledUtc is null &&
            !subscription.CancelAtPeriodEnd &&
            !ReachedCycleLimit(subscription);
    }

    /// <summary>
    /// Whether every cycle the agreement was sold for was billed.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    internal static bool ReachedCycleLimit(Subscription subscription)
        => subscription.BillingCycleLimit.HasValue && subscription.CyclesBilled >= subscription.BillingCycleLimit.Value;

    /// <summary>
    /// Whether the agreement is in its trial: the trial still runs and nothing was billed yet.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="utcNow">The current time.</param>
    internal static bool IsInTrial(Subscription subscription, DateTime utcNow)
        => subscription.CyclesBilled == 0 && subscription.TrialEndsUtc > utcNow;

    /// <summary>
    /// The end of the current period before anything cut it short. Before the first cycle that period is the trial, which
    /// has its own length.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    internal static DateTime GetFullPeriodEnd(Subscription subscription)
    {
        var periodEnd = subscription.CyclesBilled == 0 && subscription.TrialEndsUtc is { } trialEndsUtc
            ? trialEndsUtc
            : subscription.Advance(subscription.CurrentPeriodStartUtc);

        return periodEnd > subscription.CurrentPeriodEndUtc ? periodEnd : subscription.CurrentPeriodEndUtc;
    }
}
