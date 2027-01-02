using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Tracking;

internal sealed class TrackedUnitIssuedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.TrackedUnitIssued;

    protected override string DisplayText => "Serial Number Issued";

    protected override string Description => "Starts when units of a serial number or a lot are issued. " + UnitInput;
}
