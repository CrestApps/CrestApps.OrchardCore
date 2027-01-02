using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;

namespace CrestApps.OrchardCore.Inventory.AuditTrail;

/// <summary>
/// Writes purchase order changes to the Audit Trail: a change of status as its own event.
/// </summary>
internal sealed class PurchaseOrderAuditTrailObserver : IPurchaseOrderObserver
{
    private readonly InventoryAuditTrailRecorder _recorder;

    public PurchaseOrderAuditTrailObserver(InventoryAuditTrailRecorder recorder)
    {
        _recorder = recorder;
    }

    public Task CreatedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.OrderCreated, order, null);

    public Task UpdatedAsync(PurchaseOrder order, PurchaseOrderStatus? previous, CancellationToken cancellationToken = default)
        => previous is { } from && from != order.Status
            ? RecordAsync(InventoryAuditTrailEvents.OrderStatusChanged, order, from.ToString())
            : RecordAsync(InventoryAuditTrailEvents.OrderUpdated, order, null);

    public Task DeletedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        => RecordAsync(InventoryAuditTrailEvents.OrderDeleted, order, null);

    private Task RecordAsync(string name, PurchaseOrder order, string from)
        => _recorder.RecordAsync(name, order.ItemId, new InventoryDocumentAuditData
        {
            Number = order.Number,
            Name = order.Supplier,
            From = from,
            To = order.Status.ToString(),
            Currency = order.Currency,
            Total = order.Lines?.Sum(line => line.Ordered * line.UnitCost) ?? 0m,
        });
}
