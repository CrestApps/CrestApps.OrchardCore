using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using YesSql.Indexes;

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

/// <summary>
/// Indexes supplier price lists.
/// </summary>
public sealed class SupplierPriceListIndexProvider : IndexProvider<SupplierPriceList>
{
    public SupplierPriceListIndexProvider()
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SupplierPriceList> context)
    {
        context.For<SupplierPriceListIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(list => new SupplierPriceListIndex
            {
                ItemId = list.ItemId,
                SupplierAccountId = list.SupplierAccountId,
                Currency = list.Currency,
            });

        context.For<SupplierPriceIndex>()
            .ExclusiveToDocumentType()
            .Map(list => (list.Prices ?? [])
                .Where(price => !string.IsNullOrEmpty(price?.ProductId))
                .Select(price => price.ProductId)
                .Distinct(StringComparer.Ordinal)
                .Select(productId => new SupplierPriceIndex
                {
                    SupplierAccountId = list.SupplierAccountId,
                    ProductId = productId,
                }));
    }
}
