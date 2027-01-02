namespace CrestApps.OrchardCore.Tickets.Templates;

internal sealed class TicketTemplateDeletedEventSchema : TicketTemplateEventSchemaBase
{
    public override string Name => nameof(TicketTemplateDeletedEvent);

    protected override string DisplayText => "Ticket Template Deleted";

    protected override string Description => "Starts when a ticket template is deleted." + Input;
}
