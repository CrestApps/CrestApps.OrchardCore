using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Starts when stock held for a demand is let go.
/// </summary>
public sealed class StockHoldReleasedEvent : ProcurementEventActivity
{
    public StockHoldReleasedEvent(IStringLocalizer<StockHoldReleasedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.StockHoldReleased;

    public override LocalizedString DisplayText => S["Stock Hold Released"];
}
