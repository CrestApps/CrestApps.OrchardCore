using System.Globalization;
using System.Reflection;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// Submits the period of a day of a person's time for approval.
/// </summary>
public sealed class SubmitTimeApprovalTask : TimeApprovalTaskActivity<SubmitTimeApprovalTask>
{
    private readonly ITimeApprovalService _approvals;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubmitTimeApprovalTask"/> class.
    /// </summary>
    public SubmitTimeApprovalTask(ITimeApprovalService approvals, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SubmitTimeApprovalTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _approvals = approvals;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Submit Time Approval"];

    /// <summary>
    /// Gets or sets the person, by user id (Liquid).
    /// </summary>
    public string UserId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets a day of the period, as yyyy-MM-dd in the person's time zone (Liquid).
    /// </summary>
    public string Date
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var userId = await EvaluateAsync(UserId, workflowContext);

        if (userId is null || !DateOnly.TryParseExact(await EvaluateAsync(Date, workflowContext), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return Outcome("Failed");
        }

        var result = await _approvals.SubmitAsync(userId, date, null);

        workflowContext.LastResult = result.Succeeded ? result.Approval.ItemId : string.Join(" ", result.Errors);

        return Outcome(result.Succeeded ? "Done" : "Failed");
    }
}
