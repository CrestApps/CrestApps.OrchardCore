using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Starts when a ticket template is created. Input: TemplateId, Name, TicketType.
/// </summary>
public sealed class TicketTemplateCreatedEvent : TicketRecordEventActivity
{
    public TicketTemplateCreatedEvent(IStringLocalizer<TicketTemplateCreatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketTemplateCreatedEvent);

    public override LocalizedString DisplayText => S["Ticket Template Created"];
}
