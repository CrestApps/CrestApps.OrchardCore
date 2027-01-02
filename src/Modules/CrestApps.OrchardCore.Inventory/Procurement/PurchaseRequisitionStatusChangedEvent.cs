using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Starts when a purchase requisition moves to another status: submitted, ordered, received, delivered or canceled.
/// </summary>
public sealed class PurchaseRequisitionStatusChangedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionStatusChangedEvent(IStringLocalizer<PurchaseRequisitionStatusChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionStatusChanged;

    public override LocalizedString DisplayText => S["Purchase Requisition Status Changed"];
}
