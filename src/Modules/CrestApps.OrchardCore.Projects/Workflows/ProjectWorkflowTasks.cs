using System.Globalization;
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
/// Moves a project to a status its life cycle allows (closing checks its blockers).
/// </summary>
public sealed class ChangeProjectStatusTask : ProjectsTaskActivity<ChangeProjectStatusTask>
{
    private readonly ProjectStore _projects;
    private readonly IProjectService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeProjectStatusTask"/> class.
    /// </summary>
    public ChangeProjectStatusTask(ProjectStore projects, IProjectService service, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ChangeProjectStatusTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _projects = projects;
        _service = service;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Project Status"];

    /// <summary>Gets or sets the project, by id or number (Liquid).</summary>
    public string Project
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the status: Planning, Active, OnHold, Completed, Closed or Cancelled (Liquid).</summary>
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
        if (await _projects.FindByKeyAsync(await EvaluateAsync(Project, workflowContext)) is not { } project
            || !Enum.TryParse<ProjectStatus>(await EvaluateAsync(Status, workflowContext), ignoreCase: true, out var status))
        {
            return Outcome("NotFound");
        }

        var result = await _service.ChangeStatusAsync(project.ItemId, status, "Workflow");

        workflowContext.LastResult = project.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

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

/// <summary>
/// Adds a task to a project.
/// </summary>
public sealed class AddProjectTaskTask : ProjectsTaskActivity<AddProjectTaskTask>
{
    private readonly ProjectStore _projects;
    private readonly ICatalogManager<ProjectTask> _manager;
    private readonly IProjectTaskService _tasks;

    /// <summary>
    /// Initializes a new instance of the <see cref="AddProjectTaskTask"/> class.
    /// </summary>
    public AddProjectTaskTask(ProjectStore projects, ICatalogManager<ProjectTask> manager, IProjectTaskService tasks, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<AddProjectTaskTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _projects = projects;
        _manager = manager;
        _tasks = tasks;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Add Project Task"];

    /// <summary>Gets or sets the project, by id or number (Liquid).</summary>
    public string Project
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the task's title (Liquid).</summary>
    public string Title
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the hours of working time it takes; 0 adds a milestone (Liquid).</summary>
    public string Hours
    {
        get => GetProperty(() => "8");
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

        var task = await _manager.NewAsync();
        var minutes = decimal.TryParse(await EvaluateAsync(Hours, workflowContext), NumberStyles.Number, CultureInfo.InvariantCulture, out var hours) ? (int)Math.Round(hours * 60m) : 480;

        task.ProjectId = project.ItemId;
        task.Title = await EvaluateAsync(Title, workflowContext);
        task.DurationMinutes = Math.Max(0, minutes);
        task.EstimateMinutes = task.DurationMinutes;

        var result = await _tasks.CreateAsync(task);

        workflowContext.LastResult = result.Value?.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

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

/// <summary>
/// Turns a project type on or off.
/// </summary>
public sealed class SetProjectTypeActiveTask : ProjectsTaskActivity<SetProjectTypeActiveTask>
{
    private readonly ProjectTypeStore _types;
    private readonly ICatalogManager<ProjectType> _manager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetProjectTypeActiveTask"/> class.
    /// </summary>
    public SetProjectTypeActiveTask(ProjectTypeStore types, ICatalogManager<ProjectType> manager, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetProjectTypeActiveTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _types = types;
        _manager = manager;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Project Type Active"];

    /// <summary>Gets or sets the project type, by id or name (Liquid).</summary>
    public string ProjectType
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets whether the type is to be on: true or false (Liquid).</summary>
    public string Active
    {
        get => GetProperty(() => "true");
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(ProjectType, workflowContext);
        var type = string.IsNullOrEmpty(key) ? null : await _types.FindByIdAsync(key) ?? await _types.FindByNameAsync(key);

        if (type is null)
        {
            return Outcome("NotFound");
        }

        type.Active = !bool.TryParse(await EvaluateAsync(Active, workflowContext), out var active) || active;
        await _manager.UpdateAsync(type);
        workflowContext.LastResult = type.ItemId;

        return Outcome("Done");
    }
}
