namespace CrestApps.OrchardCore.Tickets.Recurring;

internal sealed class RecurringTicketCreatedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketCreatedEvent);

    protected override string DisplayText => "Recurring Ticket Created";

    protected override string Description => "Starts when an occurrence of a recurring ticket schedule opens a ticket. Input: ScheduleId, Name, TicketId, Occurrence.";
}
