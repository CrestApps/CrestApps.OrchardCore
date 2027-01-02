using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Turns an escalation chain on or off.
/// </summary>
public sealed class SetTicketEscalationChainTask : TicketTaskActivity
{
    public const string TurnOn = "On";

    public const string TurnOff = "Off";

    private readonly ICatalogManager<TicketEscalationChain> _chains;

    public SetTicketEscalationChainTask(
        ITicketService tickets,
        ICatalogManager<TicketEscalationChain> chains,
        IWorkflowExpressionEvaluator evaluator,
        IStringLocalizer<SetTicketEscalationChainTask> stringLocalizer)
        : base(tickets, evaluator, stringLocalizer)
    {
        _chains = chains;
    }

    public override string Name => nameof(SetTicketEscalationChainTask);

    public override LocalizedString DisplayText => S["Turn Escalation Chain On or Off"];

    public override bool NeedsTicket => false;

    public override IReadOnlyList<TicketTaskField> Fields =>
    [
        new("ChainId", S["Escalation chain"], S["Liquid giving the chain's id. Required."], TicketTaskFieldKind.Liquid),
        new("State", S["Turn it"], S["Whether the chain runs."], TicketTaskFieldKind.Choice, [new(TurnOn, S["On"]), new(TurnOff, S["Off"])]),
    ];

    protected override async Task<ActivityExecutionResult> RunAsync(WorkflowExecutionContext workflowContext, ITicketService tickets, string ticketId)
    {
        var chain = await _chains.FindByIdAsync(await FieldAsync("ChainId", workflowContext));

        if (chain is null)
        {
            workflowContext.LastResult = S["The escalation chain wasn't found."].Value;

            return Outcome("Failed");
        }

        chain.Enabled = (await FieldAsync("State", workflowContext)) != TurnOff;

        var validation = await _chains.ValidateAsync(chain);

        if (!validation.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));

            return Outcome("Failed");
        }

        await _chains.UpdateAsync(chain);

        return Outcome("Done");
    }
}
