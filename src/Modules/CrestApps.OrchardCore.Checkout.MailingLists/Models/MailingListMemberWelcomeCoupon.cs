namespace CrestApps.OrchardCore.Checkout.MailingLists.Models;

/// <summary>
/// The welcome coupon code issued to a mailing list member, kept in the member's properties by the welcome coupon
/// feature, so a repeated issue of the same code is known to be this member's.
/// </summary>
public sealed class MailingListMemberWelcomeCoupon
{
    /// <summary>
    /// Gets or sets the id of the issued code.
    /// </summary>
    public string CodeId { get; set; }
}
