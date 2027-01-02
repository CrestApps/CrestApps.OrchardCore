namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// What a <see cref="SubscriptionPlanChangeNote"/> tells the subscriber.
/// </summary>
public enum SubscriptionPlanChangeNoteKind
{
    /// <summary>
    /// Something the new plan gives more of.
    /// </summary>
    Gain = 0,

    /// <summary>
    /// Something the subscriber no longer has.
    /// </summary>
    Loss = 1,

    /// <summary>
    /// Something the subscriber keeps and can't add to, because they already use more than the new plan includes.
    /// </summary>
    StopsGrowing = 2,
}
