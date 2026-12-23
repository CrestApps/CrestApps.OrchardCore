using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;

/// <summary>
/// Counts the charges of an authorization in a period, and finds a charge by its key.
/// </summary>
public sealed class PaymentAuthorizationUseIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the authorization.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets the key of the charge.
    /// </summary>
    public string ChargeKey { get; set; }

    /// <summary>
    /// Gets or sets the day the charge counts on, as a day number.
    /// </summary>
    public int Day { get; set; }
}
