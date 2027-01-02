using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Starts the requisition events after a requisition is saved, deleted or moves status.
/// </summary>
internal sealed class PurchaseRequisitionWorkflowHandler : CatalogEntryHandlerBase<PurchaseRequisition>, IPurchaseRequisitionObserver
{
    public override Task CreatedAsync(CreatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionCreated, context.Model, previous: null);

    public override Task UpdatedAsync(UpdatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionUpdated, context.Model, previous: null);

    public override Task DeletedAsync(DeletedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionDeleted, context.Model, previous: null);

    public Task StatusChangedAsync(PurchaseRequisition requisition, PurchaseRequisitionStatus previous, CancellationToken cancellationToken = default)
        => RequisitionWorkflowEvents.TriggerAsync(InventoryConstants.Events.PurchaseRequisitionStatusChanged, requisition, previous);
}
