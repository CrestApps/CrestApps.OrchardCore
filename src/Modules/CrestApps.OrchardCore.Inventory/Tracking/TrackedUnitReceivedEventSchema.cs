using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Tracking;

internal sealed class TrackedUnitReceivedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.TrackedUnitReceived;

    protected override string DisplayText => "Serial Number Received";

    protected override string Description => "Starts when a serial number or a lot is received. " + UnitInput;
}
