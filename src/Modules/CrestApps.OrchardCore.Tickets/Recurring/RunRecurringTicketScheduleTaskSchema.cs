using CrestApps.OrchardCore.Tickets.Recipes.Workflows;

namespace CrestApps.OrchardCore.Tickets.Recurring;

internal sealed class RunRecurringTicketScheduleTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(RunRecurringTicketScheduleTask);

    protected override string DisplayText => "Run Recurring Ticket Schedule";

    protected override string Description => "Opens the tickets of a recurring schedule's occurrences that are due now; the last result is how many tickets it opened";

    protected override bool NeedsTicket => false;

    protected override IEnumerable<(string Name, string Description)> Fields => [("ScheduleId", "Liquid giving the schedule's id. Required.")];
}
