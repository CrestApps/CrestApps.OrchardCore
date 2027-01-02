namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

internal sealed class RmmDevicesSyncedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmDevicesSyncedEvent);

    protected override string DisplayText => "RMM Devices Synced";

    protected override string Description => "Starts when a connection's devices were synced. Input: ConnectionId, Name, Devices, Unmapped and Error.";
}
