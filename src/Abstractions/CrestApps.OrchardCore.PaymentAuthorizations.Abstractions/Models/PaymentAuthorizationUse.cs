using CrestApps.Core.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// One charge counted against an authorization.
/// </summary>
public sealed class PaymentAuthorizationUse : CatalogItem
{
    /// <summary>
    /// Gets or sets the authorization.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets the caller's key of the charge. A second attempt at the same charge has the same key and counts once.
    /// </summary>
    public string ChargeKey { get; set; }

    /// <summary>
    /// Gets or sets the amount.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the record the charge is for.
    /// </summary>
    public RecordRef Source { get; set; }

    /// <summary>
    /// Gets or sets the day the charge counts on, in the site's time zone.
    /// </summary>
    public DateOnly Day { get; set; }

    /// <summary>
    /// Gets or sets when it was reserved, in UTC.
    /// </summary>
    public DateTime ReservedUtc { get; set; }
}
