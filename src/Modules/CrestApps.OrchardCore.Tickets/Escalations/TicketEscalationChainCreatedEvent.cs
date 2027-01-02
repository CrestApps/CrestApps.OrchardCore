using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Starts when an escalation chain is created. Input: ChainId, Name, DeskId, Enabled.
/// </summary>
public sealed class TicketEscalationChainCreatedEvent : TicketRecordEventActivity
{
    public TicketEscalationChainCreatedEvent(IStringLocalizer<TicketEscalationChainCreatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationChainCreatedEvent);

    public override LocalizedString DisplayText => S["Escalation Chain Created"];
}
