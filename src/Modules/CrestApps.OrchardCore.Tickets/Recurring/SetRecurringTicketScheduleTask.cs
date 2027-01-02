using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Turns a recurring ticket schedule on or off, such as while an account's agreement is suspended.
/// </summary>
public sealed class SetRecurringTicketScheduleTask : TicketTaskActivity
{
    public const string TurnOn = "On";

    public const string TurnOff = "Off";

    private readonly ICatalogManager<RecurringTicketSchedule> _schedules;
    private readonly IClock _clock;

    public SetRecurringTicketScheduleTask(
        ITicketService tickets,
        ICatalogManager<RecurringTicketSchedule> schedules,
        IClock clock,
        IWorkflowExpressionEvaluator evaluator,
        IStringLocalizer<SetRecurringTicketScheduleTask> stringLocalizer)
        : base(tickets, evaluator, stringLocalizer)
    {
        _schedules = schedules;
        _clock = clock;
    }

    public override string Name => nameof(SetRecurringTicketScheduleTask);

    public override LocalizedString DisplayText => S["Turn Recurring Ticket Schedule On or Off"];

    public override bool NeedsTicket => false;

    public override IReadOnlyList<TicketTaskField> Fields =>
    [
        new("ScheduleId", S["Schedule"], S["Liquid giving the schedule's id. Required."], TicketTaskFieldKind.Liquid),
        new("State", S["Turn it"], S["Whether the schedule opens tickets."], TicketTaskFieldKind.Choice, [new(TurnOn, S["On"]), new(TurnOff, S["Off"])]),
    ];

    protected override async Task<ActivityExecutionResult> RunAsync(WorkflowExecutionContext workflowContext, ITicketService tickets, string ticketId)
    {
        var schedule = await _schedules.FindByIdAsync(await FieldAsync("ScheduleId", workflowContext));

        if (schedule is null)
        {
            workflowContext.LastResult = S["The recurring ticket schedule wasn't found."].Value;

            return Outcome("Failed");
        }

        var enabled = (await FieldAsync("State", workflowContext)) != TurnOff;

        // Occurrences missed while the schedule was off aren't opened late.
        if (enabled && !schedule.Enabled)
        {
            schedule.Enabled = true;
            RecurringTicketCalendar.SkipPast(schedule, _clock.UtcNow);
        }

        schedule.Enabled = enabled;
        await _schedules.UpdateAsync(schedule);

        return Outcome("Done");
    }
}
