using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// The page where a subscriber changes the card of one subscription from a signed link.
/// </summary>
public class SubscriptionCardViewModel
{
    /// <summary>
    /// Gets or sets the signed token of the link.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets or sets the subscription the link names.
    /// </summary>
    public Subscription Subscription { get; set; }

    /// <summary>
    /// Gets or sets whether the card can be changed.
    /// </summary>
    public bool CanChange { get; set; }

    /// <summary>
    /// Gets or sets whether a renewal is owed.
    /// </summary>
    public bool IsPaymentDue { get; set; }

    /// <summary>
    /// Gets or sets what the payment provider answered, or <see langword="null"/> before the subscriber changed anything.
    /// </summary>
    public RecurringPaymentMethodResult Result { get; set; }

    /// <summary>
    /// Gets or sets what other features add, such as the way to the site that was bought with the subscription.
    /// </summary>
    public IShape Additions { get; set; }
}
