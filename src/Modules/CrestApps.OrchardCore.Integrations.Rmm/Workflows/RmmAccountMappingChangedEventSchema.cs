namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

internal sealed class RmmAccountMappingChangedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmAccountMappingChangedEvent);

    protected override string DisplayText => "RMM Account Mapping Changed";

    protected override string Description => "Starts when an RMM account mapping is added, changed or removed. Input: MappingId, ConnectionId, Organization, AccountId, DeskId and Change (Created, Updated or Deleted).";
}
