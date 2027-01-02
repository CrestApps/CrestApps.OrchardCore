using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>Approves billable items for the next posting.</summary>
public sealed class ApproveBillableItemsTask(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ApproveBillableItemsTask> stringLocalizer)
    : BillingReviewTaskActivity<ApproveBillableItemsTask>(review, expressionEvaluator, stringLocalizer)
{
    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Approve Billable Items"];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => OutcomeOf(await Review.ApproveAsync(await ItemIdsAsync(workflowContext), null), workflowContext);
}
