namespace CrestApps.OrchardCore.Subscriptions.Core;

/// <summary>
/// The kinds of e-mail about a subscription, which the store can write its own templates of.
/// </summary>
public static class SubscriptionEmailKinds
{
    /// <summary>
    /// A renewal was not paid.
    /// </summary>
    public const string PastDue = "subscription-past-due";

    /// <summary>
    /// The days a subscriber keeps access without paying are ending.
    /// </summary>
    public const string GraceEnding = "subscription-grace-ending";

    /// <summary>
    /// A free trial is ending.
    /// </summary>
    public const string TrialEnding = "subscription-trial-ending";

    /// <summary>
    /// The site that was bought with a subscription was suspended.
    /// </summary>
    public const string SiteSuspended = "subscription-site-suspended";

    /// <summary>
    /// A subscription was changed to another plan.
    /// </summary>
    public const string PlanChanged = "subscription-plan-changed";
}
