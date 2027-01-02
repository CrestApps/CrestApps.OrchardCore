using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Turns a project template on or off.
/// </summary>
public sealed class SetProjectTemplateActiveTask : ProjectsTaskActivity<SetProjectTemplateActiveTask>
{
    private readonly ICatalogManager<ProjectTemplate> _templates;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetProjectTemplateActiveTask"/> class.
    /// </summary>
    public SetProjectTemplateActiveTask(ICatalogManager<ProjectTemplate> templates, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetProjectTemplateActiveTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _templates = templates;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Project Template Active"];

    /// <summary>Gets or sets the template, by id or name (Liquid).</summary>
    public string Template
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets whether the template is to be on: true or false (Liquid).</summary>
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
        var key = await EvaluateAsync(Template, workflowContext);
        var template = string.IsNullOrEmpty(key)
            ? null
            : await _templates.FindByIdAsync(key) ?? (await _templates.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, key, StringComparison.OrdinalIgnoreCase));

        if (template is null)
        {
            return Outcome("NotFound");
        }

        template.Active = !bool.TryParse(await EvaluateAsync(Active, workflowContext), out var active) || active;
        await _templates.UpdateAsync(template);
        workflowContext.LastResult = template.ItemId;

        return Outcome("Done");
    }
}
