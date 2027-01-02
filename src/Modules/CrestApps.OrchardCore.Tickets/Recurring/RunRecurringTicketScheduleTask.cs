using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Opens the tickets of a recurring schedule's occurrences that are due now, as the background task would.
/// </summary>
public sealed class RunRecurringTicketScheduleTask : TicketTaskActivity
{
    private readonly ICatalog<RecurringTicketSchedule> _schedules;
    private readonly IRecurringTicketService _recurringTickets;

    public RunRecurringTicketScheduleTask(
        ITicketService tickets,
        ICatalog<RecurringTicketSchedule> schedules,
        IRecurringTicketService recurringTickets,
        IWorkflowExpressionEvaluator evaluator,
        IStringLocalizer<RunRecurringTicketScheduleTask> stringLocalizer)
        : base(tickets, evaluator, stringLocalizer)
    {
        _schedules = schedules;
        _recurringTickets = recurringTickets;
    }

    public override string Name => nameof(RunRecurringTicketScheduleTask);

    public override LocalizedString DisplayText => S["Run Recurring Ticket Schedule"];

    public override bool NeedsTicket => false;

    public override IReadOnlyList<TicketTaskField> Fields =>
    [
        new("ScheduleId", S["Schedule"], S["Liquid giving the schedule's id. Required."], TicketTaskFieldKind.Liquid),
    ];

    protected override async Task<ActivityExecutionResult> RunAsync(WorkflowExecutionContext workflowContext, ITicketService tickets, string ticketId)
    {
        var scheduleId = await FieldAsync("ScheduleId", workflowContext);

        if (string.IsNullOrEmpty(scheduleId) || await _schedules.FindByIdAsync(scheduleId) is null)
        {
            workflowContext.LastResult = S["The recurring ticket schedule wasn't found."].Value;

            return Outcome("Failed");
        }

        var occurrences = await _recurringTickets.RunAsync(scheduleId);

        workflowContext.LastResult = occurrences.Count(occurrence => occurrence.TicketId is not null);

        return Outcome("Done");
    }
}
