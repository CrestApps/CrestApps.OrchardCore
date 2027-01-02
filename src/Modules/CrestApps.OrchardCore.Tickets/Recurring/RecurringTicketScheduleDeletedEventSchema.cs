namespace CrestApps.OrchardCore.Tickets.Recurring;

internal sealed class RecurringTicketScheduleDeletedEventSchema : RecurringTicketEventSchemaBase
{
    public override string Name => nameof(RecurringTicketScheduleDeletedEvent);

    protected override string DisplayText => "Recurring Ticket Schedule Deleted";

    protected override string Description => "Starts when a recurring ticket schedule is deleted. Input: ScheduleId, Name, TemplateId, AccountId, Enabled.";
}
