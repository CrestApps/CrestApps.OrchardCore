namespace CrestApps.OrchardCore.Tickets.Recurring;

internal sealed class RecurringTicketScheduleUpdatedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketScheduleUpdatedEvent);

    protected override string DisplayText => "Recurring Ticket Schedule Updated";

    protected override string Description => "Starts when a recurring ticket schedule changes. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.";
}
