using CrestApps.OrchardCore.Workforce.ContactCenter.Models;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.ViewModels;

/// <summary>
/// A row of the My Work list of offers: an offer the worker can take, shown in the worker's time zone.
/// </summary>
public sealed class MyOfferRow
{
    /// <summary>
    /// Gets or sets the offer.
    /// </summary>
    public IntradayOffer Offer { get; set; }

    /// <summary>
    /// Gets or sets the worker's time zone.
    /// </summary>
    public string TimeZoneId { get; set; }
}
