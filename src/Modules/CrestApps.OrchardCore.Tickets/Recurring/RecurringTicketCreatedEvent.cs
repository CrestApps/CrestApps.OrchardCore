using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Recurring;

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
