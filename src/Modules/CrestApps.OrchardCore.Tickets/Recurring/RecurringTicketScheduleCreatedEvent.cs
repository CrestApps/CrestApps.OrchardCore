using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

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
