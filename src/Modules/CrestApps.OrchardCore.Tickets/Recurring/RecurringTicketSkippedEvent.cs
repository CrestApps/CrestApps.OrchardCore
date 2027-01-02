using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Recurring;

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
