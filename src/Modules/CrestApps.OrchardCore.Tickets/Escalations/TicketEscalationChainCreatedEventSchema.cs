namespace CrestApps.OrchardCore.Tickets.Escalations;

internal sealed class TicketEscalationChainCreatedEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationChainCreatedEvent);

    protected override string DisplayText => "Escalation Chain Created";

    protected override string Description => "Starts when an escalation chain is created. Input: ChainId, Name, DeskId, Enabled.";
}
