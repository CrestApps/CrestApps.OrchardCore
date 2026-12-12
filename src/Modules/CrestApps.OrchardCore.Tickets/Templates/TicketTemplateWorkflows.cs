using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Recipes.Workflows;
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
/// Starts when a ticket template is created. Input: TemplateId, Name, TicketType.
/// </summary>
public sealed class TicketTemplateCreatedEvent : TicketRecordEventActivity
{
    public TicketTemplateCreatedEvent(IStringLocalizer<TicketTemplateCreatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketTemplateCreatedEvent);

    public override LocalizedString DisplayText => S["Ticket Template Created"];
}

/// <summary>
/// Starts when a ticket template changes. Input: TemplateId, Name, TicketType.
/// </summary>
public sealed class TicketTemplateUpdatedEvent : TicketRecordEventActivity
{
    public TicketTemplateUpdatedEvent(IStringLocalizer<TicketTemplateUpdatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketTemplateUpdatedEvent);

    public override LocalizedString DisplayText => S["Ticket Template Updated"];
}

/// <summary>
/// Starts when a ticket template is deleted. Input: TemplateId, Name, TicketType.
/// </summary>
public sealed class TicketTemplateDeletedEvent : TicketRecordEventActivity
{
    public TicketTemplateDeletedEvent(IStringLocalizer<TicketTemplateDeletedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketTemplateDeletedEvent);

    public override LocalizedString DisplayText => S["Ticket Template Deleted"];
}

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

/// <summary>
/// Opens a ticket from a ticket template, with its child tickets, checklist and starting status. The ticket's id goes to
/// <c>Workflow.Properties.TicketId</c>, so the tasks after it work on it.
/// </summary>
public sealed class CreateTicketFromTemplateTask : TicketTaskActivity
{
    public CreateTicketFromTemplateTask(IServiceProvider services, IWorkflowExpressionEvaluator evaluator, IStringLocalizer<CreateTicketFromTemplateTask> stringLocalizer) : base(services, evaluator, stringLocalizer) { }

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
        var templates = Services.GetRequiredService<ITicketTemplateService>();
        var template = await templates.FindAsync(await FieldAsync("TemplateId", workflowContext));

        if (template is null)
        {
            workflowContext.LastResult = S["The ticket template wasn't found."].Value;

            return Outcome("Failed");
        }

        _ = PartyRef.TryParse(await FieldAsync("Requester", workflowContext), out var requester);

        var result = await templates.ApplyAsync(template, new TicketCreateRequest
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

internal abstract class TicketTemplateEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: TemplateId, Name, TicketType.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class TicketTemplateCreatedEventSchema : TicketTemplateEventSchemaBase
{
    public override string Name => nameof(TicketTemplateCreatedEvent);

    protected override string DisplayText => "Ticket Template Created";

    protected override string Description => "Starts when a ticket template is created." + Input;
}

internal sealed class TicketTemplateUpdatedEventSchema : TicketTemplateEventSchemaBase
{
    public override string Name => nameof(TicketTemplateUpdatedEvent);

    protected override string DisplayText => "Ticket Template Updated";

    protected override string Description => "Starts when a ticket template changes." + Input;
}

internal sealed class TicketTemplateDeletedEventSchema : TicketTemplateEventSchemaBase
{
    public override string Name => nameof(TicketTemplateDeletedEvent);

    protected override string DisplayText => "Ticket Template Deleted";

    protected override string Description => "Starts when a ticket template is deleted." + Input;
}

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
