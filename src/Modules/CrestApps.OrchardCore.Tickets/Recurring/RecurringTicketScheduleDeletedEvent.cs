using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Starts when a recurring ticket schedule is deleted. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.
/// </summary>
public sealed class RecurringTicketScheduleDeletedEvent : TicketRecordEventActivity
{
    public RecurringTicketScheduleDeletedEvent(IStringLocalizer<RecurringTicketScheduleDeletedEvent> stringLocalizer) : base(stringLocalizer) { }

    public override string Name => nameof(RecurringTicketScheduleDeletedEvent);

    public override LocalizedString DisplayText => S["Recurring Ticket Schedule Deleted"];
}
