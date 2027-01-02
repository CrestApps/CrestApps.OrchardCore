using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Manages purchase requisitions, so their handlers number, stamp and check them.
/// </summary>
public sealed class PurchaseRequisitionManager : CatalogManager<PurchaseRequisition>
{
    public PurchaseRequisitionManager(PurchaseRequisitionStore store, IEnumerable<ICatalogEntryHandler<PurchaseRequisition>> handlers, ILogger<CatalogManager<PurchaseRequisition>> logger)
        : base(store, handlers, logger)
    {
    }
}
