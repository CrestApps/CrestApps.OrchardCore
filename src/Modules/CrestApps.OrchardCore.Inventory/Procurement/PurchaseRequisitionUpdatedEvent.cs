using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Starts when a purchase requisition is changed.
/// </summary>
public sealed class PurchaseRequisitionUpdatedEvent : ProcurementEventActivity
{
    public PurchaseRequisitionUpdatedEvent(IStringLocalizer<PurchaseRequisitionUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.PurchaseRequisitionUpdated;

    public override LocalizedString DisplayText => S["Purchase Requisition Updated"];
}
