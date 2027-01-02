using CrestApps.OrchardCore.Tickets.Recipes.Workflows;

namespace CrestApps.OrchardCore.Tickets.Recurring;

internal sealed class SetRecurringTicketScheduleTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(SetRecurringTicketScheduleTask);

    protected override string DisplayText => "Turn Recurring Ticket Schedule On or Off";

    protected override string Description => "Turns a recurring ticket schedule on or off";

    protected override bool NeedsTicket => false;

    protected override IEnumerable<(string Name, string Description)> Fields =>
    [
        ("ScheduleId", "Liquid giving the schedule's id. Required."),
        ("State", "On or Off."),
    ];
}
