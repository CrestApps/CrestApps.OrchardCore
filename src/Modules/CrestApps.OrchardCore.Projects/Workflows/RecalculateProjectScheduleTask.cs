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
/// Works out a project's schedule again.
/// </summary>
public sealed class RecalculateProjectScheduleTask : ProjectsTaskActivity<RecalculateProjectScheduleTask>
{
    private readonly ProjectStore _projects;
    private readonly IProjectScheduleService _schedule;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecalculateProjectScheduleTask"/> class.
    /// </summary>
    public RecalculateProjectScheduleTask(ProjectStore projects, IProjectScheduleService schedule, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RecalculateProjectScheduleTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _projects = projects;
        _schedule = schedule;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Recalculate Project Schedule"];

    /// <summary>Gets or sets the project, by id or number (Liquid).</summary>
    public string Project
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
        if (await _projects.FindByKeyAsync(await EvaluateAsync(Project, workflowContext)) is not { } project)
        {
            return Outcome("NotFound");
        }

        var outcome = await _schedule.RecalculateAsync(project.ItemId);

        workflowContext.LastResult = outcome.ChangedTasks;

        return Outcome(outcome.Succeeded ? "Done" : "Refused");
    }
}
