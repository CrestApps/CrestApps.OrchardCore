namespace CrestApps.OrchardCore.Tickets.Recurring;

internal sealed class RecurringTicketScheduleCreatedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketScheduleCreatedEvent);

    protected override string DisplayText => "Recurring Ticket Schedule Created";

    protected override string Description => "Starts when a recurring ticket schedule is created. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.";
}
