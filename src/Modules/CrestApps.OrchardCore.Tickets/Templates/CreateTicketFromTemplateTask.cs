using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Opens a ticket from a ticket template, with its child tickets, checklist and starting status. The ticket's id goes to
/// <c>Workflow.Properties.TicketId</c>, so the tasks after it work on it.
/// </summary>
public sealed class CreateTicketFromTemplateTask : TicketTaskActivity
{
    private readonly ITicketTemplateService _templates;

    public CreateTicketFromTemplateTask(
        ITicketService tickets,
        ITicketTemplateService templates,
        IWorkflowExpressionEvaluator evaluator,
        IStringLocalizer<CreateTicketFromTemplateTask> stringLocalizer)
        : base(tickets, evaluator, stringLocalizer)
    {
        _templates = templates;
    }

    public override string Name => nameof(CreateTicketFromTemplateTask);

    public override LocalizedString DisplayText => S["Create Ticket From Template"];

    public override bool NeedsTicket => false;

    public override IReadOnlyList<TicketTaskField> Fields =>
    [
        new("TemplateId", S["Template"], S["Liquid giving the template's id. Required."], TicketTaskFieldKind.Liquid),
        new("Subject", S["Subject"], S["Liquid; empty uses the template's subject."], TicketTaskFieldKind.Liquid),
        new("DeskId", S["Desk"], S["Empty uses the template's desk."], TicketTaskFieldKind.Desk),
        new("Requester", S["Requester"], S["Liquid giving a party as Kind:Id, such as User:4x2...; optional."], TicketTaskFieldKind.Liquid),
        new("AccountId", S["Account"], S["Liquid giving the account's content item id; optional."], TicketTaskFieldKind.Liquid),
    ];

    protected override async Task<ActivityExecutionResult> RunAsync(WorkflowExecutionContext workflowContext, ITicketService tickets, string ticketId)
    {
        var template = await _templates.FindAsync(await FieldAsync("TemplateId", workflowContext));

        if (template is null)
        {
            workflowContext.LastResult = S["The ticket template wasn't found."].Value;

            return Outcome("Failed");
        }

        _ = PartyRef.TryParse(await FieldAsync("Requester", workflowContext), out var requester);

        var result = await _templates.ApplyAsync(template, new TicketCreateRequest
        {
            Subject = await FieldAsync("Subject", workflowContext),
            DeskId = await FieldAsync("DeskId", workflowContext),
            Requester = requester,
            AccountId = await FieldAsync("AccountId", workflowContext),
            Channel = "Workflow",
        }, Actor);

        if (!result.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", result.Errors);

            return Outcome("Failed");
        }

        workflowContext.Properties[TicketWorkflowInput.TicketId] = result.Ticket.ContentItemId;
        workflowContext.LastResult = result.Ticket.ContentItemId;

        return Outcome("Done");
    }
}
