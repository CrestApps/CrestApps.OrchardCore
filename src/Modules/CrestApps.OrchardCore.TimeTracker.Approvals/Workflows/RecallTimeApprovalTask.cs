using System.Reflection;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// Recalls a submitted or approved time approval.
/// </summary>
public sealed class RecallTimeApprovalTask : TimeApprovalTaskActivity<RecallTimeApprovalTask>
{
    private readonly ITimeApprovalService _approvals;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecallTimeApprovalTask"/> class.
    /// </summary>
    public RecallTimeApprovalTask(ITimeApprovalService approvals, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RecallTimeApprovalTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _approvals = approvals;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Recall Time Approval"];

    /// <summary>
    /// Gets or sets the approval, by id (Liquid).
    /// </summary>
    public string ApprovalId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets why (Liquid).
    /// </summary>
    public string Reason
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var result = await _approvals.RecallAsync(await EvaluateAsync(ApprovalId, workflowContext), S["Workflow"], await EvaluateAsync(Reason, workflowContext));

        workflowContext.LastResult = result.Succeeded ? result.Approval.ItemId : result.Code;

        return Outcome(result.Succeeded ? "Done" : "Failed");
    }
}
