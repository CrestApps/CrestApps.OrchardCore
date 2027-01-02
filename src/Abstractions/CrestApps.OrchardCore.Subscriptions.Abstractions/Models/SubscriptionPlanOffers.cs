namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// What the plan of an agreement can be changed to.
/// </summary>
/// <param name="Problem">Why it can't be changed, or <see cref="SubscriptionPlanChangeProblem.None"/>.</param>
/// <param name="Offers">The plans, the one the agreement is on included when it is still sold.</param>
public sealed record SubscriptionPlanOffers(SubscriptionPlanChangeProblem Problem, IReadOnlyList<SubscriptionPlanOffer> Offers)
{
    /// <summary>
    /// Gets a value indicating whether there is another plan to change to.
    /// </summary>
    public bool CanChange => Problem == SubscriptionPlanChangeProblem.None && Offers.Any(offer => !offer.IsCurrent);
}
