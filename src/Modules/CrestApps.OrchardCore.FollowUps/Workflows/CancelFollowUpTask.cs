using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

/// <summary>
/// Cancels the open follow-ups of a kind about a record, so their remaining steps are never sent. Writes how many
/// were canceled to the output <c>CanceledFollowUps</c>.
/// </summary>
public sealed class CancelFollowUpTask : FollowUpTaskActivity<CancelFollowUpTask>
{
    private readonly IFollowUpService _followUps;

    /// <summary>
    /// Initializes a new instance of the <see cref="CancelFollowUpTask"/> class.
    /// </summary>
    public CancelFollowUpTask(IFollowUpService followUps, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CancelFollowUpTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _followUps = followUps;
    }

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Cancel Follow-up Task"];

    /// <summary>
    /// Gets or sets why the follow-up is canceled, shown on its timeline (Liquid).
    /// </summary>
    public string Reason
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"])];

    /// <inheritdoc />
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var kind = await EvaluateAsync(FollowUpKind, workflowContext);
        var subjectKind = await EvaluateAsync(SubjectKind, workflowContext);
        var subjectId = await EvaluateAsync(SubjectId, workflowContext);

        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(subjectKind) || string.IsNullOrEmpty(subjectId))
        {
            return Outcome("NotFound");
        }

        var canceled = await _followUps.CancelAsync(kind, new RecordRef(subjectKind, subjectId), await EvaluateAsync(Reason, workflowContext));

        workflowContext.Output["CanceledFollowUps"] = canceled;
        workflowContext.LastResult = canceled;

        return Outcome(canceled > 0 ? "Done" : "NotFound");
    }
}
