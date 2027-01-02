using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Indexes software licenses by number, product, account and expiry.
/// </summary>
public sealed class SoftwareLicenseIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the product.
    /// </summary>
    public string Product { get; set; }

    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the last valid day as a number such as 20261120, or <see langword="null"/>.
    /// </summary>
    public int? ExpiresDay { get; set; }
}
