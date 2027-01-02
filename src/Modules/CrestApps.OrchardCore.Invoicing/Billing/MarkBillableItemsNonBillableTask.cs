using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>Takes billable items off the bill.</summary>
public sealed class MarkBillableItemsNonBillableTask(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MarkBillableItemsNonBillableTask> stringLocalizer)
    : BillingReviewTaskActivity<MarkBillableItemsNonBillableTask>(review, expressionEvaluator, stringLocalizer)
{
    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Mark Billable Items Non-Billable"];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => OutcomeOf(await Review.MarkNonBillableAsync(await ItemIdsAsync(workflowContext), await EvaluateAsync(Reason, workflowContext), null), workflowContext);
}
