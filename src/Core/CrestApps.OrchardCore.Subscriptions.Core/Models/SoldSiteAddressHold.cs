namespace CrestApps.OrchardCore.Subscriptions.Core.Models;

/// <summary>
/// What one checkout holds while it is paid for.
/// </summary>
public sealed class SoldSiteAddressHold
{
    /// <summary>
    /// Gets or sets the name of the site, its URL prefix and its domains, as far as it has them.
    /// </summary>
    public string[] Addresses { get; set; } = [];

    /// <summary>
    /// Gets or sets the id of the buyer's account, who may pay for the same address in another checkout.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets when the hold ends.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }
}
