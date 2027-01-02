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
