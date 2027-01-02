using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Starts when a purchase requisition is deleted.
/// </summary>
public sealed class PurchaseRequisitionDeletedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionDeletedEvent(IStringLocalizer<PurchaseRequisitionDeletedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionDeleted;

    public override LocalizedString DisplayText => S["Purchase Requisition Deleted"];
}
