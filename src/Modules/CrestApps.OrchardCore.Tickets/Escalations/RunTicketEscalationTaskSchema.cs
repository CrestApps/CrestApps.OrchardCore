using CrestApps.OrchardCore.Tickets.Recipes.Workflows;

namespace CrestApps.OrchardCore.Tickets.Escalations;

internal sealed class RunTicketEscalationTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(RunTicketEscalationTask);

    protected override string DisplayText => "Run Ticket Escalation";

    protected override string Description => "Runs the escalation steps a service-level warning or breach starts on a ticket, once per timer; the last result is how many ran";

    protected override IEnumerable<(string Name, string Description)> Fields =>
    [
        ("TimerId", "Liquid giving the service-level timer's id. Required."),
        ("Metric", "Liquid giving the timer's metric, such as Resolution."),
        ("Trigger", "Breach or Warning."),
    ];
}
