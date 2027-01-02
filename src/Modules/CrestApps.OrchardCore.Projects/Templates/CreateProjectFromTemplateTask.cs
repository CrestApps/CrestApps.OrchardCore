using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Creates a project from a template.
/// </summary>
public sealed class CreateProjectFromTemplateTask : ProjectsTaskActivity<CreateProjectFromTemplateTask>
{
    private readonly ICatalog<ProjectTemplate> _templates;
    private readonly ICatalogManager<Project> _projects;
    private readonly IProjectTemplateService _service;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateProjectFromTemplateTask"/> class.
    /// </summary>
    public CreateProjectFromTemplateTask(ICatalog<ProjectTemplate> templates, ICatalogManager<Project> projects, IProjectTemplateService service, ILocalClock localClock, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CreateProjectFromTemplateTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _templates = templates;
        _projects = projects;
        _service = service;
        _localClock = localClock;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Create Project From Template"];

    /// <summary>Gets or sets the template, by id or name (Liquid).</summary>
    public string Template
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the new project's name (Liquid).</summary>
    public string ProjectName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the account the project is for (Liquid).</summary>
    public string Account
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the start day, yyyy-MM-dd (Liquid).</summary>
    public string StartDate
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
        var key = await EvaluateAsync(Template, workflowContext);
        var template = string.IsNullOrEmpty(key)
            ? null
            : await _templates.FindByIdAsync(key) ?? (await _templates.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, key, StringComparison.OrdinalIgnoreCase));

        if (template is null)
        {
            return Outcome("NotFound");
        }

        var project = await _projects.NewAsync();

        project.Name = await EvaluateAsync(ProjectName, workflowContext) ?? template.Name;
        project.AccountId = await EvaluateAsync(Account, workflowContext);
        project.StartDate = DateOnly.TryParse(await EvaluateAsync(StartDate, workflowContext), System.Globalization.CultureInfo.InvariantCulture, out var start) ? start : DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        var result = await _service.CreateProjectAsync(template.ItemId, project);

        workflowContext.LastResult = result.Value?.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
