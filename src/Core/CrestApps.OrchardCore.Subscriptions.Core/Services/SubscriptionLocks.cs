namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The lock that everything changing one agreement takes, so that a webhook, a sweep, an operator and the subscriber change
/// it one after another.
/// </summary>
internal static class SubscriptionLocks
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(2);

    public static string GetKey(string subscriptionId)
        => "SUBSCRIPTION_" + subscriptionId;
}
