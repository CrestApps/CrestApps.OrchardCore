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

    /// <summary>
    /// The subscription names the site now, but the site could not be suspended, or switched on again, as the subscription
    /// asks. The log has the error. Nothing tries again before the subscription changes, so an operator has to.
    /// </summary>
    StateNotChanged,

    /// <summary>
    /// The site is linked, or was sold without a subscription, and is disabled, but not by billing: it stays off, whatever the
    /// customer pays, until an operator enables it.
    /// </summary>
    SiteDisabled,

    /// <summary>
    /// The job could not be saved as created, so it is still open and nothing was linked. The log has the error.
    /// </summary>
    NotSaved,
}
