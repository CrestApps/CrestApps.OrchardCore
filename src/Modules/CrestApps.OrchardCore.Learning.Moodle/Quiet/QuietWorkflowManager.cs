using System.Text.Json.Nodes;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Quiet;

/// <summary>
/// Starts no workflow from an event while quiet work runs: a workflow that welcomes every new user would otherwise write to
/// everybody who is moved here.
/// </summary>
internal sealed class QuietWorkflowManager : IWorkflowManager
{
    private readonly IWorkflowManager _inner;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuietWorkflowManager"/> class.
    /// </summary>
    /// <param name="inner">The service that runs the workflows.</param>
    public QuietWorkflowManager(IWorkflowManager inner)
    {
        _inner = inner;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<WorkflowExecutionContext>> TriggerEventAsync(string name, IDictionary<string, object> input = null, string correlationId = null, bool isExclusive = false, bool isAlwaysCorrelated = false)
        => QuietWork.IsActive
            ? []
            : await _inner.TriggerEventAsync(name, input, correlationId, isExclusive, isAlwaysCorrelated);

    /// <inheritdoc />
    public Workflow NewWorkflow(WorkflowType workflowType, string correlationId = null)
        => _inner.NewWorkflow(workflowType, correlationId);

    /// <inheritdoc />
    public Task<WorkflowExecutionContext> CreateWorkflowExecutionContextAsync(WorkflowType workflowType, Workflow workflow, IDictionary<string, object> input = null)
        => _inner.CreateWorkflowExecutionContextAsync(workflowType, workflow, input);

    /// <inheritdoc />
    public Task<ActivityContext> CreateActivityExecutionContextAsync(ActivityRecord activityRecord, JsonObject properties)
        => _inner.CreateActivityExecutionContextAsync(activityRecord, properties);

    /// <inheritdoc />
    public Task<WorkflowExecutionContext> StartWorkflowAsync(WorkflowType workflowType, ActivityRecord startActivity = null, IDictionary<string, object> input = null, string correlationId = null)
        => _inner.StartWorkflowAsync(workflowType, startActivity, input, correlationId);

    /// <inheritdoc />
    public Task<WorkflowExecutionContext> StartChildWorkflowAsync(WorkflowType workflowType, WorkflowExecutionContext parentContext, string parentActivityId, IDictionary<string, object> input = null)
        => _inner.StartChildWorkflowAsync(workflowType, parentContext, parentActivityId, input);

    /// <inheritdoc />
    public Task<WorkflowExecutionContext> RestartWorkflowAsync(WorkflowType workflowType, IDictionary<string, object> input = null, string correlationId = null)
        => _inner.RestartWorkflowAsync(workflowType, input, correlationId);

    /// <inheritdoc />
    public Task<WorkflowExecutionContext> ResumeWorkflowAsync(Workflow workflow, BlockingActivity awaitingActivity, IDictionary<string, object> input = null)
        => _inner.ResumeWorkflowAsync(workflow, awaitingActivity, input);

    /// <inheritdoc />
    public Task<WorkflowExecutionContext> RetryActivityAsync(Workflow workflow, string activityId)
        => _inner.RetryActivityAsync(workflow, activityId);

    /// <inheritdoc />
    public Task<WorkflowExecutionContext> RunDueRetryAsync(Workflow workflow)
        => _inner.RunDueRetryAsync(workflow);

    /// <inheritdoc />
    public Task ResumeParentOfStoppedChildAsync(Workflow child, string reason)
        => _inner.ResumeParentOfStoppedChildAsync(child, reason);

    /// <inheritdoc />
    public Task<IEnumerable<ActivityRecord>> ExecuteWorkflowAsync(WorkflowExecutionContext workflowExecutionContext, ActivityRecord activity)
        => _inner.ExecuteWorkflowAsync(workflowExecutionContext, activity);
}
