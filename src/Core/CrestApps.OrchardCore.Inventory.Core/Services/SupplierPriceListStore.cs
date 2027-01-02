using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Stores supplier price lists, concurrency-checked, in the <c>Inventory</c> collection.
/// </summary>
public sealed class SupplierPriceListStore : DocumentCatalog<SupplierPriceList, SupplierPriceListIndex>
{
    public SupplierPriceListStore(ISession session)
        : base(session)
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Finds a supplier's price list.
    /// </summary>
    /// <param name="supplierAccountId">The supplier's account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The price list, or <see langword="null"/> when the supplier has none.</returns>
    public async Task<SupplierPriceList> FindBySupplierAsync(string supplierAccountId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(supplierAccountId))
        {
            return null;
        }

        var id = supplierAccountId.Trim();

        return await Session.Query<SupplierPriceList, SupplierPriceListIndex>(index => index.SupplierAccountId == id, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Lists the price lists that price a product.
    /// </summary>
    /// <param name="productId">The product's content item id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The price lists.</returns>
    public async Task<IReadOnlyList<SupplierPriceList>> ListByProductAsync(string productId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(productId))
        {
            return [];
        }

        var lists = await Session.Query<SupplierPriceList, SupplierPriceIndex>(index => index.ProductId == productId, collection: CollectionName)
            .ListAsync(cancellationToken);

        return [.. lists.DistinctBy(list => list.ItemId, StringComparer.Ordinal)];
    }
}
