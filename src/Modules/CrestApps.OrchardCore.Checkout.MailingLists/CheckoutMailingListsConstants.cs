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
    /// <summary>
    /// The member profile fields the welcome coupon fills (<c>MailingListMember.Fields</c>), which a list's provider can
    /// map to its own fields and the e-mail templates read as <c>{{ Values.Name }}</c>.
    /// </summary>
    public static class ProfileFields
    {
        /// <summary>
        /// The welcome code.
        /// </summary>
        public const string WelcomeCode = "WelcomeCode";

        /// <summary>
        /// When the welcome code stops working, in the site's time zone.
        /// </summary>
        public const string WelcomeCodeExpires = "WelcomeCodeExpires";
    }

    /// <summary>
    /// The value of the e-mails (<c>{{ Values.WelcomeCodeUrl }}</c>) that links to the discount with the code.
    /// </summary>
    public const string WelcomeCodeUrlValue = "WelcomeCodeUrl";

    public static class Features
    {
        /// <summary>
        /// The welcome coupon a mailing list gives its new members: a one-time code of a Checkout coupon.
        /// </summary>
        public const string WelcomeCoupon = "CrestApps.OrchardCore.Checkout.MailingLists";
    }
}
