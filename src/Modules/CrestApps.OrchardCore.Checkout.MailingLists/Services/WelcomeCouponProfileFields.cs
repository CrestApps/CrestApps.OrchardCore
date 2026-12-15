using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Checkout.MailingLists.Services;

/// <summary>
/// Names the member profile fields the welcome coupon fills, so a list's provider can map them (such as to Mailchimp
/// merge fields) and the member page can name them.
/// </summary>
internal sealed class WelcomeCouponProfileFields : IMailingListProfileFieldProvider
{
    internal readonly IStringLocalizer S;

    public WelcomeCouponProfileFields(IStringLocalizer<WelcomeCouponProfileFields> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public IEnumerable<MailingListProfileField> GetFields()
    {
        yield return new(CheckoutMailingListsConstants.ProfileFields.WelcomeCode, S["Welcome code"]);
        yield return new(CheckoutMailingListsConstants.ProfileFields.WelcomeCodeExpires, S["Welcome code end"]);
    }
}
