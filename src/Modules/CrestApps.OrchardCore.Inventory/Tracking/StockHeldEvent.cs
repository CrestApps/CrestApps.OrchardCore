using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Starts when stock is held for a demand, such as a purchase requisition.
/// </summary>
public sealed class StockHeldEvent : ProcurementEventActivity
{
    public StockHeldEvent(IStringLocalizer<StockHeldEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.StockHeld;

    public override LocalizedString DisplayText => S["Stock Held"];
}
