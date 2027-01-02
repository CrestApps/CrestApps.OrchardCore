using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Turns an expense category or policy on or off.
/// </summary>
public sealed class SetExpenseCategoryEnabledTask : ExpensesTaskActivity<SetExpenseCategoryEnabledTask>
{
    private readonly ExpenseCategoryStore _categories;
    private readonly ICatalogManager<ExpenseCategory> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetExpenseCategoryEnabledTask"/> class.
    /// </summary>
    public SetExpenseCategoryEnabledTask(ExpenseCategoryStore categories, ICatalogManager<ExpenseCategory> manager, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetExpenseCategoryEnabledTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _categories = categories;
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Expense Category Enabled"];

    /// <summary>Gets or sets the category, by id or name (Liquid).</summary>
    public string ExpenseCategory
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets whether it can be chosen: true or false (Liquid).</summary>
    public string Enabled
    {
        get => GetProperty(() => "true");
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(ExpenseCategory, workflowContext);
        var category = string.IsNullOrEmpty(key) ? null : await _categories.FindByIdAsync(key) ?? await _categories.FindByNameAsync(key);

        if (category is null)
        {
            return Outcome("NotFound");
        }

        category.Enabled = !bool.TryParse(await EvaluateAsync(Enabled, workflowContext), out var enabled) || enabled;
        await _manager.UpdateAsync(category);
        workflowContext.LastResult = category.ItemId;

        return Outcome("Done");
    }
}
