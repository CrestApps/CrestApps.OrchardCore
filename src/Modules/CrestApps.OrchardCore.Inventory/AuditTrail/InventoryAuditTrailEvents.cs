using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Inventory.AuditTrail;

/// <summary>
/// The Audit Trail events of the inventory documents: purchase requisitions and
/// purchase orders added, changed, moved to another status or removed.
/// </summary>
internal sealed class InventoryAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "Inventory";
    public const string RequisitionCreated = "PurchaseRequisitionCreated";
    public const string RequisitionUpdated = "PurchaseRequisitionUpdated";
    public const string RequisitionDeleted = "PurchaseRequisitionDeleted";
    public const string RequisitionStatusChanged = "PurchaseRequisitionStatusChanged";
    public const string OrderCreated = "PurchaseOrderCreated";
    public const string OrderUpdated = "PurchaseOrderUpdated";
    public const string OrderDeleted = "PurchaseOrderDeleted";
    public const string OrderStatusChanged = "PurchaseOrderStatusChanged";

    public void Configure(AuditTrailOptions options)
    {
        options.For<InventoryAuditTrailEvents>(CategoryName, S => S["Inventory"])
            .WithEvent(RequisitionCreated, S => S["Purchase requisition added"], S => S["Someone added a purchase requisition."], enableByDefault: true)
            .WithEvent(RequisitionUpdated, S => S["Purchase requisition changed"], S => S["A purchase requisition or its lines changed."], enableByDefault: true)
            .WithEvent(RequisitionDeleted, S => S["Purchase requisition removed"], S => S["Someone removed a purchase requisition."], enableByDefault: true)
            .WithEvent(RequisitionStatusChanged, S => S["Purchase requisition status changed"], S => S["A purchase requisition was submitted, ordered, received, delivered or canceled."], enableByDefault: true)
            .WithEvent(OrderCreated, S => S["Purchase order added"], S => S["Someone added a purchase order."], enableByDefault: true)
            .WithEvent(OrderUpdated, S => S["Purchase order changed"], S => S["A purchase order or its lines changed."], enableByDefault: true)
            .WithEvent(OrderDeleted, S => S["Purchase order removed"], S => S["Someone removed a purchase order."], enableByDefault: true)
            .WithEvent(OrderStatusChanged, S => S["Purchase order status changed"], S => S["A purchase order was ordered, received or canceled."], enableByDefault: true);
    }
}
