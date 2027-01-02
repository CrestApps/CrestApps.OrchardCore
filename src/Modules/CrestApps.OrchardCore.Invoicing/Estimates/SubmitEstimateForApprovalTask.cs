using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Submits a draft estimate whose margin or discount crosses a threshold for approval.
/// </summary>
public sealed class SubmitEstimateForApprovalTask : EstimateTaskActivity<SubmitEstimateForApprovalTask>
{
    public SubmitEstimateForApprovalTask(IEstimateManager estimates, IEstimateCommandService commands, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SubmitEstimateForApprovalTask> stringLocalizer)
        : base(estimates, commands, expressionEvaluator, stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Submit Estimate for Approval"];

    /// <inheritdoc />
    protected override Task<EstimateCommandResult> RunAsync(Estimate estimate, WorkflowExecutionContext workflowContext)
        => Commands.SubmitForApprovalAsync(estimate.ItemId, S["Workflow"].Value);
}
