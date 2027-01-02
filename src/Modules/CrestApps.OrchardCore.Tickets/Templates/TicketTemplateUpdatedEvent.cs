using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Starts when a ticket template changes. Input: TemplateId, Name, TicketType.
/// </summary>
public sealed class TicketTemplateUpdatedEvent : TicketRecordEventActivity
{
    public TicketTemplateUpdatedEvent(IStringLocalizer<TicketTemplateUpdatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketTemplateUpdatedEvent);

    public override LocalizedString DisplayText => S["Ticket Template Updated"];
}
