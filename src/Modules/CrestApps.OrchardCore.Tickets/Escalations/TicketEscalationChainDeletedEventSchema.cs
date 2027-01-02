namespace CrestApps.OrchardCore.Tickets.Escalations;

internal sealed class TicketEscalationChainDeletedEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationChainDeletedEvent);

    protected override string DisplayText => "Escalation Chain Deleted";

    protected override string Description => "Starts when an escalation chain is deleted. Input: ChainId, Name, DeskId, Enabled.";
}
