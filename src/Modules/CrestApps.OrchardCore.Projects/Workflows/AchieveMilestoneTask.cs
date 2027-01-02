using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Marks a milestone achieved.
/// </summary>
public sealed class AchieveMilestoneTask : ProjectsTaskActivity<AchieveMilestoneTask>
{
    private readonly ProjectTaskStore _taskStore;
    private readonly IProjectTaskService _tasks;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchieveMilestoneTask"/> class.
    /// </summary>
    public AchieveMilestoneTask(ProjectTaskStore taskStore, IProjectTaskService tasks, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<AchieveMilestoneTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _taskStore = taskStore;
        _tasks = tasks;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Achieve Milestone"];

    /// <summary>Gets or sets the milestone, by id or number (Liquid).</summary>
    public string Task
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
        if (await _taskStore.FindByKeyAsync(await EvaluateAsync(Task, workflowContext)) is not { } task)
        {
            return Outcome("NotFound");
        }

        var result = await _tasks.AchieveMilestoneAsync(task.ItemId, "Workflow");

        workflowContext.LastResult = task.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
