using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Starts workflows when stock is held for a requisition or let go.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class StockHoldWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<StockHeldEvent, Procurement.ProcurementEventDisplayDriver<StockHeldEvent>>();
        services.AddActivity<StockHoldReleasedEvent, Procurement.ProcurementEventDisplayDriver<StockHoldReleasedEvent>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockReservationObserver, TrackingWorkflowHandler>());
    }
}
