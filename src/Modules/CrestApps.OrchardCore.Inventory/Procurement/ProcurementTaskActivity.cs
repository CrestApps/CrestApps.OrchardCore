using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// A procurement task that reads ids from Liquid expressions.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class ProcurementTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    protected ProcurementTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    protected IStringLocalizer S { get; }

    public override LocalizedString Category => S["Procurement"];

    /// <summary>
    /// Gets or sets the requisition's id, or ids separated by commas (Liquid).
    /// </summary>
    public string RequisitionId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    protected async Task<IReadOnlyList<string>> RequisitionIdsAsync(WorkflowExecutionContext workflowContext)
    {
        var value = string.IsNullOrWhiteSpace(RequisitionId)
            ? null
            : await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(RequisitionId), workflowContext, null);

        return string.IsNullOrWhiteSpace(value)
            ? []
            : [.. value.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)];
    }
}
