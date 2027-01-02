namespace CrestApps.OrchardCore.Subscriptions.Core;

/// <summary>
/// The names of routes other features link to.
/// </summary>
public static class SubscriptionRouteNames
{
    /// <summary>
    /// The page a signed link opens, where the subscriber changes the card of one subscription.
    /// </summary>
    public const string Card = "SubscriptionCard";

    /// <summary>
    /// Where the payment provider sends the subscriber back to after they typed a card.
    /// </summary>
    public const string CardChanged = "SubscriptionCardChanged";

    /// <summary>
    /// The signed-in customer's subscriptions, on their storefront account.
    /// </summary>
    public const string AccountSubscriptions = "AccountSubscriptions";

    /// <summary>
    /// Sends the signed-in owner of a subscription to the page where they change its card.
    /// </summary>
    public const string AccountSubscriptionCard = "AccountSubscriptionCard";

    /// <summary>
    /// Where the signed-in owner of a subscription chooses another plan.
    /// </summary>
    public const string AccountSubscriptionPlan = "AccountSubscriptionPlan";

    /// <summary>
    /// What another plan costs and changes, before the signed-in owner agrees to it.
    /// </summary>
    public const string AccountSubscriptionPlanReview = "AccountSubscriptionPlanReview";

    /// <summary>
    /// Takes back a change of plan that waits for the end of the paid period.
    /// </summary>
    public const string AccountSubscriptionPlanKeep = "AccountSubscriptionPlanKeep";
}
