using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Workflows;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Starts the escalation chain events.
/// </summary>
internal sealed class TicketEscalationChainWorkflowHandler : TicketRecordWorkflowHandler<TicketEscalationChain>
{
    protected override string CreatedEvent => nameof(TicketEscalationChainCreatedEvent);

    protected override string UpdatedEvent => nameof(TicketEscalationChainUpdatedEvent);

    protected override string DeletedEvent => nameof(TicketEscalationChainDeletedEvent);

    protected override Dictionary<string, object> Input(TicketEscalationChain record)
        => new()
        {
            ["ChainId"] = record.ItemId,
            ["Name"] = record.Name,
            ["DeskId"] = record.DeskId,
            ["Enabled"] = record.Enabled,
        };
}
