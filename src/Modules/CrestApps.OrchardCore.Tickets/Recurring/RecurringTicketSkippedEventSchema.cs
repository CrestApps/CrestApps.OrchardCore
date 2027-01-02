namespace CrestApps.OrchardCore.Tickets.Recurring;

internal sealed class RecurringTicketSkippedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketSkippedEvent);

    protected override string DisplayText => "Recurring Ticket Skipped";

    protected override string Description => "Starts when an occurrence is skipped because the previous ticket is still open. Input: ScheduleId, Name, TicketId (the open ticket), Occurrence.";
}
