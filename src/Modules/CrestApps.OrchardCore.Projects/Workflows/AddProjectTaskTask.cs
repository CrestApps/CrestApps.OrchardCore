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
