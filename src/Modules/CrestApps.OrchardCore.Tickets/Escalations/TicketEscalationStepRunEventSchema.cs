namespace CrestApps.OrchardCore.Tickets.Escalations;

internal sealed class TicketEscalationStepRunEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationStepRunEvent);

    protected override string DisplayText => "Ticket Escalation Step Run";

    protected override string Description => "Starts when an escalation step runs on a ticket. Input: TicketId, ChainId, StepId, StepName, Metric, Trigger (Warning or Breach), NotifiedUserIds.";
}
