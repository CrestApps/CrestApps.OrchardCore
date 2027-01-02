namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// Why the plan of an agreement can't be changed, or was not.
/// </summary>
public enum SubscriptionPlanChangeProblem
{
    /// <summary>
    /// Nothing stands in the way.
    /// </summary>
    None = 0,

    /// <summary>
    /// The agreement isn't running: it waits for a payment, is paused, or has ended.
    /// </summary>
    NotRunning,

    /// <summary>
    /// The agreement was canceled and only runs to the end of the paid period.
    /// </summary>
    Ending,

    /// <summary>
    /// The agreement was sold for a fixed number of cycles.
    /// </summary>
    FixedTerm,

    /// <summary>
    /// The agreement bills more than the plan alone.
    /// </summary>
    SeveralItems,

    /// <summary>
    /// The payment method of the agreement can't change what it bills.
    /// </summary>
    NotSupported,

    /// <summary>
    /// What the plan delivers, such as a site, is still being prepared.
    /// </summary>
    NotReady,

    /// <summary>
    /// Another change is waiting for the end of the paid period.
    /// </summary>
    ChangeWaiting,

    /// <summary>
    /// The plan isn't offered to this subscriber.
    /// </summary>
    NotOffered,

    /// <summary>
    /// The agreement is on this plan already.
    /// </summary>
    SamePlan,

    /// <summary>
    /// What was shown to the subscriber is no longer what the change costs, or was shown too long ago.
    /// </summary>
    QuoteOutdated,

    /// <summary>
    /// The payment provider could not take what is due today. Nothing was changed.
    /// </summary>
    PaymentRefused,

    /// <summary>
    /// The payment provider refused the change. Nothing was changed.
    /// </summary>
    ProviderRefused,

    /// <summary>
    /// The payment provider could not be reached to say what the change costs.
    /// </summary>
    ProviderUnavailable,

    /// <summary>
    /// The payment provider gave no answer yet. The change is finished in the background.
    /// </summary>
    InProgress,

    /// <summary>
    /// Something else is changing the agreement right now.
    /// </summary>
    Busy,

    /// <summary>
    /// The agreement doesn't exist.
    /// </summary>
    NotFound,
}
