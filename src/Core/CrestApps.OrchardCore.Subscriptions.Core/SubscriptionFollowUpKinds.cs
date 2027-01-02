namespace CrestApps.OrchardCore.Subscriptions.Core;

/// <summary>
/// The kinds of follow-up about a subscription. They are stored, so they never change.
/// </summary>
public static class SubscriptionFollowUpKinds
{
    /// <summary>
    /// A renewal was not paid. Counted from the first failure.
    /// </summary>
    public const string PastDue = "SubscriptionPastDue";

    /// <summary>
    /// The days a subscriber keeps access without paying are ending. Counted from their end.
    /// </summary>
    public const string GraceEnding = "SubscriptionGraceEnding";

    /// <summary>
    /// A free trial is ending. Counted from its end.
    /// </summary>
    public const string TrialEnding = "SubscriptionTrialEnding";
}
