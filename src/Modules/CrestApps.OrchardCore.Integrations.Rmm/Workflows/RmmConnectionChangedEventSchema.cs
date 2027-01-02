namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

internal sealed class RmmConnectionChangedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmConnectionChangedEvent);

    protected override string DisplayText => "RMM Connection Changed";

    protected override string Description => "Starts when an RMM connection is added, changed or removed. Input: ConnectionId, Name, Provider, Enabled and Change (Created, Updated or Deleted).";
}
