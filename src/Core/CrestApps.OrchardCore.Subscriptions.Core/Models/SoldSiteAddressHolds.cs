using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.Subscriptions.Core.Models;

/// <summary>
/// The names and addresses of sites that buyers are paying for right now, so nobody else pays for the same one meanwhile.
/// </summary>
public sealed class SoldSiteAddressHolds : Document
{
    /// <summary>
    /// Gets or sets the holds, by checkout session.
    /// </summary>
    public Dictionary<string, SoldSiteAddressHold> Holds { get; set; } = [];
}
