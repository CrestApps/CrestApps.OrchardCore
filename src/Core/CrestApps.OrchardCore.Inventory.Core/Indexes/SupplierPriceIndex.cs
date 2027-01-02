using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// One row per product a supplier price list prices, to find the suppliers that sell a product.
/// </summary>
public sealed class SupplierPriceIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the supplier's account.
    /// </summary>
    public string SupplierAccountId { get; set; }

    /// <summary>
    /// Gets or sets the content item id of the product.
    /// </summary>
    public string ProductId { get; set; }
}
