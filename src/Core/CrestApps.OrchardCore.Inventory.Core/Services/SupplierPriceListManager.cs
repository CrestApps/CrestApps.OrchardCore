using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Manages supplier price lists, so their handler checks them the same way for the supplier's editor and a recipe.
/// </summary>
public sealed class SupplierPriceListManager : CatalogManager<SupplierPriceList>
{
    public SupplierPriceListManager(SupplierPriceListStore store, IEnumerable<ICatalogEntryHandler<SupplierPriceList>> handlers, ILogger<CatalogManager<SupplierPriceList>> logger)
        : base(store, handlers, logger)
    {
    }
}
