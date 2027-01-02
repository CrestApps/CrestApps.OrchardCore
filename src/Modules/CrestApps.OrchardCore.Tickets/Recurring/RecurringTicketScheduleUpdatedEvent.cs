using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Starts when a recurring ticket schedule changes. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.
/// </summary>
public sealed class RecurringTicketScheduleUpdatedEvent : TicketRecordEventActivity
{
    public RecurringTicketScheduleUpdatedEvent(IStringLocalizer<RecurringTicketScheduleUpdatedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(RecurringTicketScheduleUpdatedEvent);

    public override LocalizedString DisplayText => S["Recurring Ticket Schedule Updated"];
}
