namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// What the buyer of a site is told once the checkout is complete.
/// </summary>
public class SoldSiteConfirmationViewModel
{
    /// <summary>
    /// Gets or sets the name of the site.
    /// </summary>
    public string SiteTitle { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site exists.
    /// </summary>
    public bool IsReady { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site waits for its payment.
    /// </summary>
    public bool IsAwaitingPayment { get; set; }

    /// <summary>
    /// Gets or sets the address of the person who is invited to run the site, or <see langword="null"/> when they have a password.
    /// </summary>
    public string InvitedEmail { get; set; }
}
