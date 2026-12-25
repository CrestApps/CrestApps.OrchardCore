namespace CrestApps.OrchardCore.Marketing;

public static class MarketingConstants
{
    public const string Feature = "CrestApps.OrchardCore.Marketing";

    /// <summary>
    /// The route of the page a campaign email's unsubscribe link opens.
    /// </summary>
    public const string UnsubscribeRouteName = "MarketingUnsubscribe";

    /// <summary>
    /// The request group of Orchard Core's Rate Limits the unsubscribe page is tagged with: anyone can call it with a
    /// token, so guessing tokens is held to 30 a minute per network.
    /// </summary>
    public const string UnsubscribeRateLimitGroup = "marketing-unsubscribe";

    /// <summary>
    /// The YesSql collection customers' purchase records, segments and campaigns live in.
    /// </summary>
    public const string CollectionName = "Marketing";
}
