using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Starts when a serial number or lot is changed, such as its note, or more units of a lot arrive.
/// </summary>
public sealed class TrackedUnitUpdatedEvent : ProcurementEventActivity
{
    public TrackedUnitUpdatedEvent(IStringLocalizer<TrackedUnitUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.TrackedUnitUpdated;

    public override LocalizedString DisplayText => S["Serial Number Updated"];
}
