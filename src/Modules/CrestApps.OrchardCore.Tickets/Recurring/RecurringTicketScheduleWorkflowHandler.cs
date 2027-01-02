using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Workflows;

namespace CrestApps.OrchardCore.Tickets.Recurring;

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
