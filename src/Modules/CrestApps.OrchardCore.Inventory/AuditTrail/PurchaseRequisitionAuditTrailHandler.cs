using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;

namespace CrestApps.OrchardCore.Inventory.AuditTrail;

/// <summary>
/// Writes purchase requisition changes to the Audit Trail.
/// </summary>
internal sealed class PurchaseRequisitionAuditTrailHandler : CatalogEntryHandlerBase<PurchaseRequisition>, IPurchaseRequisitionObserver
{
    private readonly InventoryAuditTrailRecorder _recorder;

    public PurchaseRequisitionAuditTrailHandler(InventoryAuditTrailRecorder recorder)
    {
        _recorder = recorder;
    }

    public override Task CreatedAsync(CreatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionCreated, context.Model, null);

    public override Task UpdatedAsync(UpdatedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionUpdated, context.Model, null);

    public override Task DeletedAsync(DeletedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionDeleted, context.Model, null);

    public Task StatusChangedAsync(PurchaseRequisition requisition, PurchaseRequisitionStatus previous, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.RequisitionStatusChanged, requisition, previous.ToString());

    private Task RecordAsync(string name, PurchaseRequisition requisition, string from)
        => _recorder.RecordAsync(name, requisition.ItemId, new InventoryDocumentAuditData
        {
            Number = requisition.Number,
            Name = requisition.Title,
            From = from,
            To = requisition.Status.ToString(),
            Currency = requisition.Currency,
            Total = requisition.Lines?.Sum(line => line.Quantity * line.UnitCost) ?? 0m,
        });
}
