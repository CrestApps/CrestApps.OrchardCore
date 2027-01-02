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
/// Approves a submitted expense report, optionally rejecting some of its items.
/// </summary>
public sealed class ApproveExpenseReportTask : ExpensesTaskActivity<ApproveExpenseReportTask>
{
    private readonly IExpenseReportService _reports;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApproveExpenseReportTask"/> class.
    /// </summary>
    public ApproveExpenseReportTask(IExpenseReportService reports, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ApproveExpenseReportTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _reports = reports;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Approve Expense Report"];

    /// <summary>Gets or sets the report's id (Liquid).</summary>
    public string Report
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the ids of the items to reject, separated by commas (Liquid).</summary>
    public string RejectedItems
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

        var rejected = (await EvaluateAsync(RejectedItems, workflowContext))?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

        return Done(await _reports.ApproveAsync(reportId, S["Workflow"], rejected), workflowContext);
    }
}
