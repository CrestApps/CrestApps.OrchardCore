using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// A task of Expenses whose settings are Liquid strings.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class ExpensesTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpensesTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ExpensesTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>Gets the string localizer.</summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Expenses"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <summary>
    /// Evaluates a Liquid setting.
    /// </summary>
    /// <param name="expression">The setting.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when empty.</returns>
    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// Ends the task with what a report command did.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>Done, or Refused with the reasons as the last result.</returns>
    protected ActivityExecutionResult Done(ExpenseResult result, WorkflowExecutionContext workflowContext)
    {
        if (!result.Succeeded)
        {
            workflowContext.LastResult = string.Join(" ", result.Errors);

            return Outcome("Refused");
        }

        workflowContext.LastResult = result.Report.ItemId;

        return Outcome("Done");
    }
}
