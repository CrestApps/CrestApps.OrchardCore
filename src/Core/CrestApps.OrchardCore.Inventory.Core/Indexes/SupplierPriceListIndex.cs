using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// One row per supplier price list, to find a supplier's list.
/// </summary>
public sealed class SupplierPriceListIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the supplier's account.
    /// </summary>
    public string SupplierAccountId { get; set; }

    /// <summary>
    /// Gets or sets the currency of the prices.
    /// </summary>
    public string Currency { get; set; }
}
