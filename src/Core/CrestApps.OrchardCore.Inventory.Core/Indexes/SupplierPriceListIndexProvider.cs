using CrestApps.OrchardCore.Inventory.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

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
