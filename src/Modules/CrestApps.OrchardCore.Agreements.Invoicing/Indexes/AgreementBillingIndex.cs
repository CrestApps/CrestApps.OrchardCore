using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Indexes;

/// <summary>
/// What was billed of an agreement, for the lookups by agreement and the hourly run.
/// </summary>
public sealed class AgreementBillingIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets whether nothing more happens to it.
    /// </summary>
    public bool IsSettled { get; set; }
}
