namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// What became of a change of plan.
/// </summary>
/// <param name="Problem">Why nothing was changed, or <see cref="SubscriptionPlanChangeProblem.None"/>.</param>
/// <param name="Subscription">The agreement as it is now.</param>
/// <param name="Error">What the payment provider answered, for an operator. It is not written for a customer.</param>
public sealed record SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem Problem, Subscription Subscription, string Error = null)
{
    /// <summary>
    /// Gets a value indicating whether the change was made or is scheduled.
    /// </summary>
    public bool Succeeded => Problem == SubscriptionPlanChangeProblem.None;
}
