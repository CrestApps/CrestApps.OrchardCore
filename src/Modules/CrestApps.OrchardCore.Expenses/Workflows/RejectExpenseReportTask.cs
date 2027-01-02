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
/// Rejects a submitted expense report.
/// </summary>
public sealed class RejectExpenseReportTask : ExpensesTaskActivity<RejectExpenseReportTask>
{
    private readonly IExpenseReportService _reports;

    /// <summary>
    /// Initializes a new instance of the <see cref="RejectExpenseReportTask"/> class.
    /// </summary>
    public RejectExpenseReportTask(IExpenseReportService reports, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RejectExpenseReportTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _reports = reports;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Reject Expense Report"];

    /// <summary>Gets or sets the report's id (Liquid).</summary>
    public string Report
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets why (Liquid).</summary>
    public string Reason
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

        return Done(await _reports.RejectAsync(reportId, S["Workflow"], await EvaluateAsync(Reason, workflowContext)), workflowContext);
    }
}
