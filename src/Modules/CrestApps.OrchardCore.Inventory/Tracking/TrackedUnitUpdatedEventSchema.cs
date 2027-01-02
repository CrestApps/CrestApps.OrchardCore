using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Tracking;

internal sealed class TrackedUnitUpdatedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.TrackedUnitUpdated;

    protected override string DisplayText => "Serial Number Updated";

    protected override string Description => "Starts when a serial number or a lot is changed. " + UnitInput;
}
