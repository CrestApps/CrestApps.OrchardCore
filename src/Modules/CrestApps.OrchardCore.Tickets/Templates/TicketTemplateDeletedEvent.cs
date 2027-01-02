using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Starts when a ticket template is deleted. Input: TemplateId, Name, TicketType.
/// </summary>
public sealed class TicketTemplateDeletedEvent : TicketRecordEventActivity
{
    public TicketTemplateDeletedEvent(IStringLocalizer<TicketTemplateDeletedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketTemplateDeletedEvent);

    public override LocalizedString DisplayText => S["Ticket Template Deleted"];
}
