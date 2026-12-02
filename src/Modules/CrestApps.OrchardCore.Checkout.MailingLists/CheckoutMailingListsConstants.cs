namespace CrestApps.OrchardCore.Checkout.MailingLists;

/// <summary>
/// Names of the bridge between Checkout coupons and mailing lists.
/// </summary>
public static class CheckoutMailingListsConstants
{
    /// <summary>
    /// The purpose of the keyed hash in a welcome coupon's idempotency key.
    /// </summary>
    public const string WelcomeCouponHashPurpose = "MailingLists.WelcomeCoupon";

    /// <summary>
    /// The feature ids of the bridge.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The welcome coupon a mailing list gives its new members: a one-time code of a Checkout coupon.
        /// </summary>
        public const string WelcomeCoupon = "CrestApps.OrchardCore.Checkout.MailingLists";
    }
}
