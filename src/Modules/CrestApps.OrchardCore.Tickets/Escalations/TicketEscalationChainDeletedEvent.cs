using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Starts when an escalation chain is deleted. Input: ChainId, Name, DeskId, Enabled.
/// </summary>
public sealed class TicketEscalationChainDeletedEvent : TicketRecordEventActivity
{
    public TicketEscalationChainDeletedEvent(IStringLocalizer<TicketEscalationChainDeletedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationChainDeletedEvent);

    public override LocalizedString DisplayText => S["Escalation Chain Deleted"];
}
