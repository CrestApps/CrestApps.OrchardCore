using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Workflows;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Starts the ticket template events.
/// </summary>
internal sealed class TicketTemplateWorkflowHandler : TicketRecordWorkflowHandler<TicketTemplate>
{
    protected override string CreatedEvent => nameof(TicketTemplateCreatedEvent);

    protected override string UpdatedEvent => nameof(TicketTemplateUpdatedEvent);

    protected override string DeletedEvent => nameof(TicketTemplateDeletedEvent);

    protected override Dictionary<string, object> Input(TicketTemplate record)
        => new()
        {
            ["TemplateId"] = record.ItemId,
            ["Name"] = record.Name,
            ["TicketType"] = record.TicketType,
        };
}
