using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The rules of a change of plan that need nothing but the agreement: what it costs today, and what the agreement is once
/// it takes effect.
/// </summary>
public static class SubscriptionPlanChanges
{
    // A payment provider starts the next period at the end of the last one, give or take its own clock.
    private static readonly TimeSpan _periodTolerance = TimeSpan.FromHours(1);

    /// <summary>
    /// Works out what changing now charges and gives back. Within the same interval both are for the rest of the period;
    /// with another interval a whole new period is charged and starts today.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="offer">The new plan.</param>
    /// <param name="utcNow">The moment of the change.</param>
    /// <returns>The charge and the credit, rounded to the currency.</returns>
    public static (decimal Charge, decimal Credit) Prorate(Subscription subscription, SubscriptionPlanOffer offer, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(offer);

        var period = subscription.CurrentPeriodEndUtc - subscription.CurrentPeriodStartUtc;
        var left = subscription.CurrentPeriodEndUtc - utcNow;
        var share = period <= TimeSpan.Zero || left <= TimeSpan.Zero
            ? 0m
            : Math.Min(1m, (decimal)left.Ticks / period.Ticks);

        return (
            Money.Round(HasSameInterval(subscription, offer) ? offer.Amount * share : offer.Amount, subscription.Currency),
            Money.Round(subscription.TotalAmount * share, subscription.Currency));
    }

    /// <summary>
    /// Says whether a plan is billed on the interval the agreement is billed on.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="offer">The plan.</param>
    /// <returns>Whether the intervals are the same.</returns>
    public static bool HasSameInterval(Subscription subscription, SubscriptionPlanOffer offer)
        => offer.DurationType == subscription.DurationType && Math.Max(1, offer.BillingDuration) == Math.Max(1, subscription.BillingDuration);

    /// <summary>
    /// Says whether a change that waits for the end of the paid period is due.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="utcNow">The time, or the start of the period being recorded.</param>
    /// <returns>Whether it is due.</returns>
    public static bool IsDue(Subscription subscription, DateTime utcNow)
        => subscription?.PlanChange is { State: SubscriptionPlanChangeState.Scheduled } change && change.EffectiveUtc - _periodTolerance <= utcNow;

    /// <summary>
    /// Puts an agreement on the plan of its pending change.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="utcNow">The time it happens.</param>
    /// <param name="periodEndUtc">The end of the period the payment provider started with the change, when it told.</param>
    /// <returns>What changed, for the handlers of the agreement.</returns>
    public static SubscriptionPlanChanged Complete(Subscription subscription, DateTime utcNow, DateTime? periodEndUtc = null)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        var change = subscription.PlanChange ?? throw new InvalidOperationException($"The subscription '{subscription.ItemId}' has no change of plan to finish.");
        var replacedKinds = change.ReplacedKinds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var previousPlanId = subscription.ReferenceId;
        var previousTitle = subscription.Title;
        var startsPeriod = !change.AtPeriodEnd &&
            !SubscriptionTransitionRules.IsInTrial(subscription, change.ProrationUtc) &&
            (change.DurationType != subscription.DurationType || change.BillingDuration != subscription.BillingDuration);
        var removed = subscription.Entitlements
            .Where(entitlement => replacedKinds.Contains(entitlement.Kind) && !change.Entitlements.Any(granted => AreSame(granted, entitlement)))
            .ToArray();

        foreach (var entitlement in subscription.Entitlements.Where(entitlement => replacedKinds.Contains(entitlement.Kind)).ToArray())
        {
            subscription.Entitlements.Remove(entitlement);
        }

        foreach (var entitlement in change.Entitlements)
        {
            subscription.Entitlements.Add(entitlement);
        }

        subscription.Title = change.Title;
        subscription.ReferenceId = change.PlanId;
        subscription.ReferenceVersionId = change.PlanVersionId;
        subscription.PriceId = change.PriceId;
        subscription.PlanQuantity = change.Quantity;
        subscription.Amount = change.Amount;
        subscription.TaxAmount = 0m;
        subscription.BillingDuration = change.BillingDuration;
        subscription.DurationType = change.DurationType;
        subscription.Lines.Clear();
        subscription.Lines.Add(new SubscriptionLine
        {
            ItemId = change.PlanVersionId,
            Description = change.Title,
            UnitPrice = change.Amount,
        });

        if (startsPeriod)
        {
            subscription.CyclesBilled++;
            subscription.CurrentPeriodStartUtc = change.ProrationUtc;
            subscription.CurrentPeriodEndUtc = periodEndUtc ?? subscription.Advance(change.ProrationUtc);
            subscription.NextBillingUtc = subscription.CurrentPeriodEndUtc;
        }

        subscription.PlanChange = null;
        subscription.PlanChangedUtc = utcNow;
        subscription.Events.Add(new SubscriptionEvent
        {
            CreatedUtc = utcNow,
            Type = SubscriptionEventType.Changed,
            Source = change.RequestedBy,
            Message = change.DueNow > 0m
                ? $"The plan was changed from '{previousTitle}' to '{change.Title}', and {CurrencyFormat.WithCode(change.DueNow, subscription.Currency)} was billed for it."
                : $"The plan was changed from '{previousTitle}' to '{change.Title}'.",
        });

        return new SubscriptionPlanChanged(previousPlanId, previousTitle, change, removed);
    }

    private static bool AreSame(SubscriptionEntitlement left, SubscriptionEntitlement right)
        => string.Equals(left.Kind, right.Kind, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(left.Value, right.Value, StringComparison.OrdinalIgnoreCase);
}
