namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

internal sealed class RmmAlertRaisedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmAlertRaisedEvent);

    protected override string DisplayText => "RMM Alert Raised";

    protected override string Description => "Starts when an RMM alert opens a ticket. Input: AlertId, ConnectionId, AlertKey, TicketId, AccountId, DeviceName, Severity, Title, Status and Resolved.";
}
