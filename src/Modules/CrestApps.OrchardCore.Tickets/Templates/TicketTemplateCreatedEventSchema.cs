namespace CrestApps.OrchardCore.Tickets.Templates;

internal sealed class TicketTemplateCreatedEventSchema : TicketTemplateEventSchemaBase
{
    public override string Name => nameof(TicketTemplateCreatedEvent);

    protected override string DisplayText => "Ticket Template Created";

    protected override string Description => "Starts when a ticket template is created." + Input;
}
