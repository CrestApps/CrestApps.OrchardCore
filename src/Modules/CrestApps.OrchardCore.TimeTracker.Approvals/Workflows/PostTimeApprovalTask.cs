using System.Reflection;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// Posts an approved time approval again, such as after posting failed.
/// </summary>
public sealed class PostTimeApprovalTask : TimeApprovalTaskActivity<PostTimeApprovalTask>
{
    private readonly IEnumerable<ITimeEntryPostingService> _posting;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostTimeApprovalTask"/> class.
    /// </summary>
    public PostTimeApprovalTask(IEnumerable<ITimeEntryPostingService> posting, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<PostTimeApprovalTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _posting = posting;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Post Time Approval"];

    /// <summary>
    /// Gets or sets the approval, by id (Liquid).
    /// </summary>
    public string ApprovalId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var approvalId = await EvaluateAsync(ApprovalId, workflowContext);

        if (approvalId is null || !_posting.Any())
        {
            return Outcome("Failed");
        }

        foreach (var posting in _posting)
        {
            var result = await posting.PostAsync(approvalId);

            if (!result.Succeeded)
            {
                workflowContext.LastResult = result.Code;

                return Outcome("Failed");
            }
        }

        workflowContext.LastResult = approvalId;

        return Outcome("Done");
    }
}
