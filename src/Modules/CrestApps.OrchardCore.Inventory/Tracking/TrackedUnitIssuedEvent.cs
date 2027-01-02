using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Starts when units of a serial number or lot are issued.
/// </summary>
public sealed class TrackedUnitIssuedEvent : ProcurementEventActivity
{
    public TrackedUnitIssuedEvent(IStringLocalizer<TrackedUnitIssuedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => InventoryConstants.Events.TrackedUnitIssued;

    public override LocalizedString DisplayText => S["Serial Number Issued"];
}
