namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

internal sealed class RmmAlertClearedEventSchema : RmmEventSchema
{
    public override string Name => nameof(RmmAlertClearedEvent);

    protected override string DisplayText => "RMM Alert Cleared";

    protected override string Description => "Starts when an RMM alert clears. Input: AlertId, ConnectionId, AlertKey, TicketId, AccountId, DeviceName, Severity, Title, Status and Resolved (whether its ticket was solved).";
}
