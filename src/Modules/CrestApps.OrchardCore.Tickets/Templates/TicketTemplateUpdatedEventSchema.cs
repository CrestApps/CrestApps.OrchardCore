namespace CrestApps.OrchardCore.Tickets.Templates;

internal sealed class TicketTemplateUpdatedEventSchema : TicketTemplateEventSchemaBase
{
    public override string Name => nameof(TicketTemplateUpdatedEvent);

    protected override string DisplayText => "Ticket Template Updated";

    protected override string Description => "Starts when a ticket template changes." + Input;
}
