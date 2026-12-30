namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Whether a site an operator created by hand was linked to the subscription it was sold with.
/// </summary>
public enum HandMadeSiteLink
{
    /// <summary>
    /// The subscription names the site now, so the site is suspended when the customer stops paying.
    /// </summary>
    Linked,

    /// <summary>
    /// The site was not sold with a subscription, so there is nothing to link it to.
    /// </summary>
    NoSubscription,

    /// <summary>
    /// No tenant here answers at the address given, or the one that does belongs to another purchase. The site keeps
    /// running when the customer stops paying, until an operator disables it.
    /// </summary>
    SiteNotFound,
}
