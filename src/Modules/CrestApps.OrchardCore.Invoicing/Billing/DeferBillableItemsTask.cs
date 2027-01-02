using System.Globalization;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>Leaves billable items for a later bill.</summary>
public sealed class DeferBillableItemsTask(IBillingReviewService review, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<DeferBillableItemsTask> stringLocalizer)
    : BillingReviewTaskActivity<DeferBillableItemsTask>(review, expressionEvaluator, stringLocalizer)
{
    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Defer Billable Items"];

    /// <summary>Gets or sets the day they come back, yyyy-MM-dd (Liquid).</summary>
    public string Until
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var until = DateOnly.TryParseExact(await EvaluateAsync(Until, workflowContext), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : (DateOnly?)null;

        return OutcomeOf(await Review.DeferAsync(await ItemIdsAsync(workflowContext), until, await EvaluateAsync(Reason, workflowContext), null), workflowContext);
    }
}
