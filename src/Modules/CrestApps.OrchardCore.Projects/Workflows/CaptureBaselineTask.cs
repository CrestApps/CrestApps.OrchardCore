using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Captures a baseline of a project.
/// </summary>
public sealed class CaptureBaselineTask : ProjectsTaskActivity<CaptureBaselineTask>
{
    private readonly ProjectStore _projects;
    private readonly IProjectService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="CaptureBaselineTask"/> class.
    /// </summary>
    public CaptureBaselineTask(ProjectStore projects, IProjectService service, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CaptureBaselineTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _projects = projects;
        _service = service;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Capture Baseline"];

    /// <summary>Gets or sets the project, by id or number (Liquid).</summary>
    public string Project
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the baseline's name (Liquid).</summary>
    public string Title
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

        var result = await _service.CaptureBaselineAsync(project.ItemId, await EvaluateAsync(Title, workflowContext), "Workflow");

        workflowContext.LastResult = result.Value?.Baselines?.LastOrDefault()?.Id;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
