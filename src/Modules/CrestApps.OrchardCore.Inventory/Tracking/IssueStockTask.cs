using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Issues units of a stock item, by serial number for a serialized item, to a customer.
/// </summary>
public sealed class IssueStockTask : TaskActivity<IssueStockTask>
{
    private readonly IStockIssueService _issues;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    public IssueStockTask(IStockIssueService issues, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<IssueStockTask> stringLocalizer)
    {
        _issues = issues;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    private IStringLocalizer S { get; }

    public override LocalizedString Category => S["Procurement"];

    public override LocalizedString DisplayText => S["Issue Stock"];

    /// <summary>
    /// Gets or sets the stock item's id (Liquid).
    /// </summary>
    public string StockItemId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the serial numbers, separated by commas, for a serialized item (Liquid).
    /// </summary>
    public string SerialNumbers
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets how many units, for an item that isn't serialized (Liquid).
    /// </summary>
    public string Quantity
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the customer account the units go to (Liquid).
    /// </summary>
    public string AccountId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var serials = SerialNumberText.Split(await EvaluateAsync(SerialNumbers, workflowContext));
        var quantity = serials.Count > 0 ? serials.Count : int.TryParse(await EvaluateAsync(Quantity, workflowContext), out var value) ? value : 0;
        var result = await _issues.IssueAsync(new StockIssue
        {
            StockItemId = await EvaluateAsync(StockItemId, workflowContext),
            Quantity = quantity,
            SerialNumbers = serials,
            AccountId = await EvaluateAsync(AccountId, workflowContext),
            Reason = S["Issued by a workflow."].Value,
        }, new StockActor(null, S["Workflow"].Value));

        workflowContext.LastResult = result.Succeeded ? result.Units.Select(unit => unit.ItemId).ToArray() : string.Join(" ", result.Errors);

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
        => string.IsNullOrWhiteSpace(expression)
            ? null
            : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();
}
