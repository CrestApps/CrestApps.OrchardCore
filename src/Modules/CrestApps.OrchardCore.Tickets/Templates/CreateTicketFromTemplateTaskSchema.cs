using CrestApps.OrchardCore.Tickets.Recipes.Workflows;

namespace CrestApps.OrchardCore.Tickets.Templates;

internal sealed class CreateTicketFromTemplateTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(CreateTicketFromTemplateTask);

    protected override string DisplayText => "Create Ticket From Template";

    protected override string Description => "Opens a ticket from a ticket template, with its child tickets, checklist and starting status; its id goes to Workflow.Properties.TicketId";

    protected override bool NeedsTicket => false;

    protected override IEnumerable<(string Name, string Description)> Fields =>
    [
        ("TemplateId", "Liquid giving the template's id. Required."),
        ("Subject", "Liquid giving the subject; empty uses the template's."),
        ("DeskId", "The desk's id; empty uses the template's."),
        ("Requester", "Liquid giving the requester as Kind:Id."),
        ("AccountId", "Liquid giving the account's content item id."),
    ];
}
