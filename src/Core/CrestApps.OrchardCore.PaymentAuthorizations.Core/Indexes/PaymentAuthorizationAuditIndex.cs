using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;

/// <summary>
/// Finds the audit entry of an authorization that was deleted.
/// </summary>
public sealed class PaymentAuthorizationAuditIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the authorization that was deleted.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets when it was deleted, in UTC.
    /// </summary>
    public DateTime DeletedUtc { get; set; }
}
