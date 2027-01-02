using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Starts when a serial number or lot is received.
/// </summary>
public sealed class TrackedUnitReceivedEvent : ProcurementEventActivity
{
    public TrackedUnitReceivedEvent(IStringLocalizer<TrackedUnitReceivedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.TrackedUnitReceived;

    public override LocalizedString DisplayText => S["Serial Number Received"];
}
