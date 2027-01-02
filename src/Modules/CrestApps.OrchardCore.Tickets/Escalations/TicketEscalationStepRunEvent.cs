using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Starts when an escalation step runs on a ticket. Input: TicketId, ChainId, StepId, StepName, Metric, Trigger
/// (Warning or Breach), NotifiedUserIds (comma separated).
/// </summary>
public sealed class TicketEscalationStepRunEvent : TicketRecordEventActivity
{
    public TicketEscalationStepRunEvent(IStringLocalizer<TicketEscalationStepRunEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationStepRunEvent);

    public override LocalizedString DisplayText => S["Ticket Escalation Step Run"];
}
