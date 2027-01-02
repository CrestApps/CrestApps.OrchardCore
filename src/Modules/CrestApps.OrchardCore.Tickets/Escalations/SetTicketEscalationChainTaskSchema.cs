using CrestApps.OrchardCore.Tickets.Recipes.Workflows;

namespace CrestApps.OrchardCore.Tickets.Escalations;

internal sealed class SetTicketEscalationChainTaskSchema : TicketTaskSchemaBase
{
    public override string Name => nameof(SetTicketEscalationChainTask);

    protected override string DisplayText => "Turn Escalation Chain On or Off";

    protected override string Description => "Turns an escalation chain on or off";

    protected override bool NeedsTicket => false;

    protected override IEnumerable<(string Name, string Description)> Fields =>
    [
        ("ChainId", "Liquid giving the chain's id. Required."),
        ("State", "On or Off."),
    ];
}
