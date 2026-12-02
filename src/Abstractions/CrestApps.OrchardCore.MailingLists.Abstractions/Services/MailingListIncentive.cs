namespace CrestApps.OrchardCore.MailingLists.Services;

/// <summary>
/// An incentive a feature gives a person for signing up, such as the one-time discount code of the Checkout bridge
/// (<c>CrestApps.OrchardCore.Checkout.MailingLists</c>). An observer sets it on
/// <see cref="MailingListMemberContext.Incentive"/>, and the confirmation page and the e-mails show it.
/// </summary>
public sealed class MailingListIncentive
{
    /// <summary>
    /// Gets the code the person uses to redeem the offer.
    /// </summary>
    public string Code { get; init; }

    /// <summary>
    /// Gets the absolute link that redeems the offer, when it has one.
    /// </summary>
    public string Url { get; init; }

    /// <summary>
    /// Gets the offer in words, such as "15% off".
    /// </summary>
    public string Description { get; init; }

    /// <summary>
    /// Gets when the offer ends (UTC), when it has an end. Convert it with <c>ILocalClock</c> before showing it.
    /// </summary>
    public DateTime? ExpiresUtc { get; init; }
}
