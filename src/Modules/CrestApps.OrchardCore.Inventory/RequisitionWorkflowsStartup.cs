using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Procurement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Starts workflows when a requisition is created, changed, deleted or moves status, and submits, orders and delivers
/// requisitions from tasks.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class RequisitionWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<PurchaseRequisitionCreatedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionCreatedEvent>>();
        services.AddActivity<PurchaseRequisitionUpdatedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionUpdatedEvent>>();
        services.AddActivity<PurchaseRequisitionDeletedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionDeletedEvent>>();
        services.AddActivity<PurchaseRequisitionStatusChangedEvent, ProcurementEventDisplayDriver<PurchaseRequisitionStatusChangedEvent>>();
        services.AddActivity<SubmitPurchaseRequisitionTask, ProcurementTaskDisplayDriver<SubmitPurchaseRequisitionTask>>();
        services.AddActivity<CreatePurchaseOrdersTask, ProcurementTaskDisplayDriver<CreatePurchaseOrdersTask>>();
        services.AddActivity<DeliverPurchaseRequisitionTask, ProcurementTaskDisplayDriver<DeliverPurchaseRequisitionTask>>();
        services.TryAddScoped<PurchaseRequisitionWorkflowHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<PurchaseRequisition>, PurchaseRequisitionWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionWorkflowHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseRequisitionObserver, PurchaseRequisitionWorkflowHandler>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionWorkflowHandler>()));
    }
}
