using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Recipes.Workflows;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Starts when a recurring ticket schedule is created. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.
/// </summary>
public sealed class RecurringTicketScheduleCreatedEvent : TicketRecordEventActivity
{
    public RecurringTicketScheduleCreatedEvent(IStringLocalizer<RecurringTicketScheduleCreatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(RecurringTicketScheduleCreatedEvent);

    public override LocalizedString DisplayText => S["Recurring Ticket Schedule Created"];
}

/// <summary>
/// Starts when a recurring ticket schedule changes. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.
/// </summary>
public sealed class RecurringTicketScheduleUpdatedEvent : TicketRecordEventActivity
{
    public RecurringTicketScheduleUpdatedEvent(IStringLocalizer<RecurringTicketScheduleUpdatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(RecurringTicketScheduleUpdatedEvent);

    public override LocalizedString DisplayText => S["Recurring Ticket Schedule Updated"];
}

/// <summary>
/// Starts when a recurring ticket schedule is deleted. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.
/// </summary>
public sealed class RecurringTicketScheduleDeletedEvent : TicketRecordEventActivity
{
    public RecurringTicketScheduleDeletedEvent(IStringLocalizer<RecurringTicketScheduleDeletedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(RecurringTicketScheduleDeletedEvent);

    public override LocalizedString DisplayText => S["Recurring Ticket Schedule Deleted"];
}

/// <summary>
/// Starts when an occurrence of a recurring ticket schedule opens a ticket. Input: ScheduleId, Name, TicketId,
/// Occurrence (the occurrence, yyyy-MM-ddTHH:mm in the schedule's time zone).
/// </summary>
public sealed class RecurringTicketCreatedEvent : TicketRecordEventActivity
{
    public RecurringTicketCreatedEvent(IStringLocalizer<RecurringTicketCreatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(RecurringTicketCreatedEvent);

    public override LocalizedString DisplayText => S["Recurring Ticket Created"];
}

/// <summary>
/// Starts when an occurrence of a recurring ticket schedule is skipped because the previous ticket is still open. Input:
/// ScheduleId, Name, TicketId (the open ticket), Occurrence.
/// </summary>
public sealed class RecurringTicketSkippedEvent : TicketRecordEventActivity
{
    public RecurringTicketSkippedEvent(IStringLocalizer<RecurringTicketSkippedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(RecurringTicketSkippedEvent);

    public override LocalizedString DisplayText => S["Recurring Ticket Skipped"];
}

/// <summary>
/// Starts the recurring ticket schedule events.
/// </summary>
internal sealed class RecurringTicketScheduleWorkflowHandler : TicketRecordWorkflowHandler<RecurringTicketSchedule>
{
    protected override string CreatedEvent => nameof(RecurringTicketScheduleCreatedEvent);

    protected override string UpdatedEvent => nameof(RecurringTicketScheduleUpdatedEvent);

    protected override string DeletedEvent => nameof(RecurringTicketScheduleDeletedEvent);

    protected override Dictionary<string, object> Input(RecurringTicketSchedule record)
        => new()
        {
            ["ScheduleId"] = record.ItemId,
            ["Name"] = record.Name,
            ["TemplateId"] = record.TemplateId,
            ["AccountId"] = record.AccountId,
            ["Enabled"] = record.Enabled,
        };
}

/// <summary>
/// Starts the Recurring Ticket Created and Skipped events after a schedule's run commits.
/// </summary>
internal sealed class RecurringTicketWorkflowObserver : IRecurringTicketObserver
{
    public Task CreatedAsync(RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecurringTicketCreatedEvent), schedule, occurrence, occurrence.TicketId);

    public Task SkippedAsync(RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecurringTicketSkippedEvent), schedule, occurrence, schedule.LastTicketId);

    private static Task TriggerAsync(string name, RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, string ticketId)
    {
        var input = new Dictionary<string, object>
        {
            ["ScheduleId"] = schedule.ItemId,
            ["Name"] = schedule.Name,
            ["TicketId"] = ticketId,
            ["Occurrence"] = occurrence.Occurrence.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, schedule.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Opens the tickets of a recurring schedule's occurrences that are due now, as the background task would.
/// </summary>
public sealed class RunRecurringTicketScheduleTask : TicketTaskActivity
{
    public RunRecurringTicketScheduleTask(IServiceProvider services, IWorkflowExpressionEvaluator evaluator, IStringLocalizer<RunRecurringTicketScheduleTask> stringLocalizer) : base(services, evaluator, stringLocalizer) { }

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

        if (string.IsNullOrEmpty(scheduleId) || await Services.GetRequiredService<ICatalog<RecurringTicketSchedule>>().FindByIdAsync(scheduleId) is null)
        {
            workflowContext.LastResult = S["The recurring ticket schedule wasn't found."].Value;

            return Outcome("Failed");
        }

        var occurrences = await Services.GetRequiredService<IRecurringTicketService>().RunAsync(scheduleId);

        workflowContext.LastResult = occurrences.Count(occurrence => occurrence.TicketId is not null);

        return Outcome("Done");
    }
}

/// <summary>
/// Turns a recurring ticket schedule on or off, such as while an account's agreement is suspended.
/// </summary>
public sealed class SetRecurringTicketScheduleTask : TicketTaskActivity
{
    public const string TurnOn = "On";

    public const string TurnOff = "Off";

    public SetRecurringTicketScheduleTask(IServiceProvider services, IWorkflowExpressionEvaluator evaluator, IStringLocalizer<SetRecurringTicketScheduleTask> stringLocalizer) : base(services, evaluator, stringLocalizer) { }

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
        var manager = Services.GetRequiredService<ICatalogManager<RecurringTicketSchedule>>();
        var schedule = await manager.FindByIdAsync(await FieldAsync("ScheduleId", workflowContext));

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
            RecurringTicketCalendar.SkipPast(schedule, Services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow);
        }

        schedule.Enabled = enabled;
        await manager.UpdateAsync(schedule);

        return Outcome("Done");
    }
}

internal abstract class RecurringTicketEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class RecurringTicketScheduleCreatedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketScheduleCreatedEvent);

    protected override string DisplayText => "Recurring Ticket Schedule Created";

    protected override string Description => "Starts when a recurring ticket schedule is created. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.";
}

internal sealed class RecurringTicketScheduleUpdatedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketScheduleUpdatedEvent);

    protected override string DisplayText => "Recurring Ticket Schedule Updated";

    protected override string Description => "Starts when a recurring ticket schedule changes. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.";
}

internal sealed class RecurringTicketScheduleDeletedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketScheduleDeletedEvent);

    protected override string DisplayText => "Recurring Ticket Schedule Deleted";

    protected override string Description => "Starts when a recurring ticket schedule is deleted. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.";
}

internal sealed class RecurringTicketCreatedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketCreatedEvent);

    protected override string DisplayText => "Recurring Ticket Created";

    protected override string Description => "Starts when an occurrence of a recurring ticket schedule opens a ticket. Input: ScheduleId, Name, TicketId, Occurrence.";
}

internal sealed class RecurringTicketSkippedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketSkippedEvent);

    protected override string DisplayText => "Recurring Ticket Skipped";

    protected override string Description => "Starts when an occurrence is skipped because the previous ticket is still open. Input: ScheduleId, Name, TicketId (the open ticket), Occurrence.";
}

internal sealed class RunRecurringTicketScheduleTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(RunRecurringTicketScheduleTask);

    protected override string DisplayText => "Run Recurring Ticket Schedule";

    protected override string Description => "Opens the tickets of a recurring schedule's occurrences that are due now; the last result is how many tickets it opened";

    protected override bool NeedsTicket => false;

    protected override IEnumerable<(string Name, string Description)> Fields => [("ScheduleId", "Liquid giving the schedule's id. Required.")];
}

internal sealed class SetRecurringTicketScheduleTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(SetRecurringTicketScheduleTask);

    protected override string DisplayText => "Turn Recurring Ticket Schedule On or Off";

    protected override string Description => "Turns a recurring ticket schedule on or off";

    protected override bool NeedsTicket => false;

    protected override IEnumerable<(string Name, string Description)> Fields =>
    [
        ("ScheduleId", "Liquid giving the schedule's id. Required."),
        ("State", "On or Off."),
    ];
}
