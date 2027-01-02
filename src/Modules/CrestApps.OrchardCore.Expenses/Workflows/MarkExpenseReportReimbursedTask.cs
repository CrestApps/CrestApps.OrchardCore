using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Marks an approved expense report reimbursed.
/// </summary>
public sealed class MarkExpenseReportReimbursedTask : ExpensesTaskActivity<MarkExpenseReportReimbursedTask>
{
    private readonly IExpenseReportService _reports;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkExpenseReportReimbursedTask"/> class.
    /// </summary>
    public MarkExpenseReportReimbursedTask(IExpenseReportService reports, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MarkExpenseReportReimbursedTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _reports = reports;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Mark Expense Report Reimbursed"];

    /// <summary>Gets or sets the report's id (Liquid).</summary>
    public string Report
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the payment that paid it back (Liquid).</summary>
    public string Reference
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var reportId = await EvaluateAsync(Report, workflowContext);

        if (await _reports.FindAsync(reportId) is null)
        {
            return Outcome("NotFound");
        }

        var marked = await _reports.MarkReimbursedAsync([reportId], await EvaluateAsync(Reference, workflowContext));

        if (marked.Count == 0)
        {
            return Outcome("Refused");
        }

        workflowContext.LastResult = reportId;

        return Outcome("Done");
    }
}
