using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.Proposals.Workflows;

/// <summary>
/// Starts a workflow when a signed proposal became its agreement and its first invoice.
/// </summary>
public sealed class ProposalConvertedEvent : EventActivity
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProposalConvertedEvent"/> class.
    /// </summary>
    public ProposalConvertedEvent(IStringLocalizer<ProposalConvertedEvent> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => nameof(ProposalConvertedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Proposal Converted"];

    /// <inheritdoc/>
    public override LocalizedString Category => S["Invoicing"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}
