using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Recipes.Workflows;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Starts when an escalation chain is created. Input: ChainId, Name, DeskId, Enabled.
/// </summary>
public sealed class TicketEscalationChainCreatedEvent : TicketRecordEventActivity
{
    public TicketEscalationChainCreatedEvent(IStringLocalizer<TicketEscalationChainCreatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationChainCreatedEvent);

    public override LocalizedString DisplayText => S["Escalation Chain Created"];
}

/// <summary>
/// Starts when an escalation chain changes. Input: ChainId, Name, DeskId, Enabled.
/// </summary>
public sealed class TicketEscalationChainUpdatedEvent : TicketRecordEventActivity
{
    public TicketEscalationChainUpdatedEvent(IStringLocalizer<TicketEscalationChainUpdatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationChainUpdatedEvent);

    public override LocalizedString DisplayText => S["Escalation Chain Updated"];
}

/// <summary>
/// Starts when an escalation chain is deleted. Input: ChainId, Name, DeskId, Enabled.
/// </summary>
public sealed class TicketEscalationChainDeletedEvent : TicketRecordEventActivity
{
    public TicketEscalationChainDeletedEvent(IStringLocalizer<TicketEscalationChainDeletedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationChainDeletedEvent);

    public override LocalizedString DisplayText => S["Escalation Chain Deleted"];
}

/// <summary>
/// Starts when an escalation step runs on a ticket. Input: TicketId, ChainId, StepId, StepName, Metric, Trigger
/// (Warning or Breach), NotifiedUserIds (comma separated).
/// </summary>
public sealed class TicketEscalationStepRunEvent : TicketRecordEventActivity
{
    public TicketEscalationStepRunEvent(IStringLocalizer<TicketEscalationStepRunEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(TicketEscalationStepRunEvent);

    public override LocalizedString DisplayText => S["Ticket Escalation Step Run"];
}

/// <summary>
/// Starts the escalation chain events.
/// </summary>
internal sealed class TicketEscalationChainWorkflowHandler : TicketRecordWorkflowHandler<TicketEscalationChain>
{
    protected override string CreatedEvent => nameof(TicketEscalationChainCreatedEvent);

    protected override string UpdatedEvent => nameof(TicketEscalationChainUpdatedEvent);

    protected override string DeletedEvent => nameof(TicketEscalationChainDeletedEvent);

    protected override Dictionary<string, object> Input(TicketEscalationChain record)
        => new()
        {
            ["ChainId"] = record.ItemId,
            ["Name"] = record.Name,
            ["DeskId"] = record.DeskId,
            ["Enabled"] = record.Enabled,
        };
}

/// <summary>
/// Starts the Ticket Escalation Step Run event after the step's work commits.
/// </summary>
internal sealed class TicketEscalationWorkflowObserver : ITicketEscalationObserver
{
    public Task StepRunAsync(ContentItem ticket, TicketEscalationStepRun run, CancellationToken cancellationToken = default)
    {
        var input = new Dictionary<string, object>
        {
            ["TicketId"] = run.TicketId,
            ["ChainId"] = run.ChainId,
            ["StepId"] = run.StepId,
            ["StepName"] = run.StepName,
            ["Metric"] = run.Metric,
            ["Trigger"] = run.Trigger.ToString(),
            ["NotifiedUserIds"] = string.Join(",", run.NotifiedUserIds),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(TicketEscalationStepRunEvent), input, run.TicketId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Turns an escalation chain on or off.
/// </summary>
public sealed class SetTicketEscalationChainTask : TicketTaskActivity
{
    public const string TurnOn = "On";

    public const string TurnOff = "Off";

    public SetTicketEscalationChainTask(IServiceProvider services, IWorkflowExpressionEvaluator evaluator, IStringLocalizer<SetTicketEscalationChainTask> stringLocalizer) : base(services, evaluator, stringLocalizer) { }

    public override string Name => nameof(SetTicketEscalationChainTask);

    public override LocalizedString DisplayText => S["Turn Escalation Chain On or Off"];

    public override bool NeedsTicket => false;

    public override IReadOnlyList<TicketTaskField> Fields =>
    [
        new("ChainId", S["Escalation chain"], S["Liquid giving the chain's id. Required."], TicketTaskFieldKind.Liquid),
        new("State", S["Turn it"], S["Whether the chain runs."], TicketTaskFieldKind.Choice, [new(TurnOn, S["On"]), new(TurnOff, S["Off"])]),
    ];

    protected override async Task<ActivityExecutionResult> RunAsync(WorkflowExecutionContext workflowContext, ITicketService tickets, string ticketId)
    {
        var manager = Services.GetRequiredService<ICatalogManager<TicketEscalationChain>>();
        var chain = await manager.FindByIdAsync(await FieldAsync("ChainId", workflowContext));

        if (chain is null)
        {
            workflowContext.LastResult = S["The escalation chain wasn't found."].Value;

            return Outcome("Failed");
        }

        chain.Enabled = (await FieldAsync("State", workflowContext)) != TurnOff;

        var validation = await manager.ValidateAsync(chain);

        if (!validation.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return Outcome("Failed");
        }

        await manager.UpdateAsync(chain);

        return Outcome("Done");
    }
}

/// <summary>
/// Runs the escalation steps a service-level warning or breach starts on a ticket, as the service-level monitor does; a
/// step that ran for the timer before doesn't run again.
/// </summary>
public sealed class RunTicketEscalationTask : TicketTaskActivity
{
    public const string Warning = "Warning";

    public const string Breach = "Breach";

    public RunTicketEscalationTask(IServiceProvider services, IWorkflowExpressionEvaluator evaluator, IStringLocalizer<RunTicketEscalationTask> stringLocalizer) : base(services, evaluator, stringLocalizer) { }

    public override string Name => nameof(RunTicketEscalationTask);

    public override LocalizedString DisplayText => S["Run Ticket Escalation"];

    public override IReadOnlyList<TicketTaskField> Fields =>
    [
        new("TimerId", S["Service-level timer"], S["Liquid giving the timer's id. Required."], TicketTaskFieldKind.Liquid),
        new("Metric", S["Metric"], S["Liquid giving the timer's metric, such as Resolution."], TicketTaskFieldKind.Liquid),
        new("Trigger", S["As a"], S["Which steps run: those started by a warning or by a breach."], TicketTaskFieldKind.Choice, [new(Breach, S["Breach"]), new(Warning, S["Warning"])]),
    ];

    protected override async Task<ActivityExecutionResult> RunAsync(WorkflowExecutionContext workflowContext, ITicketService tickets, string ticketId)
    {
        var timerId = await FieldAsync("TimerId", workflowContext);

        if (string.IsNullOrEmpty(timerId))
        {
            workflowContext.LastResult = S["Give the service-level timer."].Value;

            return Outcome("Failed");
        }

        var runs = await Services.GetRequiredService<ITicketEscalationService>().RunAsync(ticketId, timerId, await FieldAsync("Metric", workflowContext), (await FieldAsync("Trigger", workflowContext)) != Warning);

        workflowContext.LastResult = runs.Count;

        return Outcome("Done");
    }
}

internal abstract class TicketEscalationEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class TicketEscalationChainCreatedEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationChainCreatedEvent);

    protected override string DisplayText => "Escalation Chain Created";

    protected override string Description => "Starts when an escalation chain is created. Input: ChainId, Name, DeskId, Enabled.";
}

internal sealed class TicketEscalationChainUpdatedEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationChainUpdatedEvent);

    protected override string DisplayText => "Escalation Chain Updated";

    protected override string Description => "Starts when an escalation chain changes. Input: ChainId, Name, DeskId, Enabled.";
}

internal sealed class TicketEscalationChainDeletedEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationChainDeletedEvent);

    protected override string DisplayText => "Escalation Chain Deleted";

    protected override string Description => "Starts when an escalation chain is deleted. Input: ChainId, Name, DeskId, Enabled.";
}

internal sealed class TicketEscalationStepRunEventSchema : TicketEscalationEventSchemaBase
{
    public override string Name => nameof(TicketEscalationStepRunEvent);

    protected override string DisplayText => "Ticket Escalation Step Run";

    protected override string Description => "Starts when an escalation step runs on a ticket. Input: TicketId, ChainId, StepId, StepName, Metric, Trigger (Warning or Breach), NotifiedUserIds.";
}

internal sealed class SetTicketEscalationChainTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(SetTicketEscalationChainTask);

    protected override string DisplayText => "Turn Escalation Chain On or Off";

    protected override string Description => "Turns an escalation chain on or off";

    protected override bool NeedsTicket => false;

    protected override IEnumerable<(string Name, string Description)> Fields =>
    [
        ("ChainId", "Liquid giving the chain's id. Required."),
        ("State", "On or Off."),
    ];
}

internal sealed class RunTicketEscalationTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(RunTicketEscalationTask);

    protected override string DisplayText => "Run Ticket Escalation";

    protected override string Description => "Runs the escalation steps a service-level warning or breach starts on a ticket, once per timer; the last result is how many ran";

    protected override IEnumerable<(string Name, string Description)> Fields =>
    [
        ("TimerId", "Liquid giving the service-level timer's id. Required."),
        ("Metric", "Liquid giving the timer's metric, such as Resolution."),
        ("Trigger", "Breach or Warning."),
    ];
}
