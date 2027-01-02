using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Starts when an escalation chain changes. Input: ChainId, Name, DeskId, Enabled.
/// </summary>
public sealed class TicketEscalationChainUpdatedEvent : TicketRecordEventActivity
{
    public TicketEscalationChainUpdatedEvent(IStringLocalizer<TicketEscalationChainUpdatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationChainUpdatedEvent);

    public override LocalizedString DisplayText => S["Escalation Chain Updated"];
}
