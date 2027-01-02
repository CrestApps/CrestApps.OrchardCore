using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Starts when a purchase requisition is created.
/// </summary>
public sealed class PurchaseRequisitionCreatedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionCreatedEvent(IStringLocalizer<PurchaseRequisitionCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionCreated;

    public override LocalizedString DisplayText => S["Purchase Requisition Created"];
}
