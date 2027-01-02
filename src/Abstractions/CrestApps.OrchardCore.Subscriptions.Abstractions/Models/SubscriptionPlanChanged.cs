namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// A change of plan that has just taken effect, as the handlers of the agreement are told.
/// </summary>
/// <param name="PreviousPlanId">The plan the agreement was on.</param>
/// <param name="PreviousTitle">The name of that plan.</param>
/// <param name="Change">The change.</param>
/// <param name="RemovedEntitlements">What the previous plan granted and the new one doesn't.</param>
public sealed record SubscriptionPlanChanged(string PreviousPlanId, string PreviousTitle, SubscriptionPlanChange Change, IReadOnlyList<SubscriptionEntitlement> RemovedEntitlements);
