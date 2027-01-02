using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Moves a project task to a status.
/// </summary>
public sealed class SetProjectTaskStatusTask : ProjectsTaskActivity<SetProjectTaskStatusTask>
{
    private readonly ProjectTaskStore _taskStore;
    private readonly IProjectTaskService _tasks;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetProjectTaskStatusTask"/> class.
    /// </summary>
    public SetProjectTaskStatusTask(ProjectTaskStore taskStore, IProjectTaskService tasks, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetProjectTaskStatusTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _taskStore = taskStore;
        _tasks = tasks;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Project Task Status"];

    /// <summary>Gets or sets the task, by id or number (Liquid).</summary>
    public string Task
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the status: NotStarted, InProgress, Blocked, Completed or Cancelled (Liquid).</summary>
    public string Status
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await _taskStore.FindByKeyAsync(await EvaluateAsync(Task, workflowContext)) is not { } task
            || !Enum.TryParse<ProjectTaskStatus>(await EvaluateAsync(Status, workflowContext), ignoreCase: true, out var status))
        {
            return Outcome("NotFound");
        }

        var result = await _tasks.SetStatusAsync(task.ItemId, status, "Workflow");

        workflowContext.LastResult = task.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
