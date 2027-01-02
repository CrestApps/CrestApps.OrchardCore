namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// How far a change of plan has come.
/// </summary>
public enum SubscriptionPlanChangeState
{
    /// <summary>
    /// The payment provider is being asked. Its answer isn't recorded here yet.
    /// </summary>
    Requested = 0,

    /// <summary>
    /// The change is agreed and takes effect when the paid period ends.
    /// </summary>
    Scheduled = 1,

    /// <summary>
    /// The change is being taken back, and the payment provider is being asked to bill the plan as before.
    /// </summary>
    Withdrawing = 2,
}
