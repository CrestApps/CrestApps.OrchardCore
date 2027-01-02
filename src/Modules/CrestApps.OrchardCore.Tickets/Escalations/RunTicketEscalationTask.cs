using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Escalations;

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
