namespace CrestApps.OrchardCore.Tickets.Escalations;

internal sealed class TicketEscalationChainUpdatedEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationChainUpdatedEvent);

    protected override string DisplayText => "Escalation Chain Updated";

    protected override string Description => "Starts when an escalation chain changes. Input: ChainId, Name, DeskId, Enabled.";
}
