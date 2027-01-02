using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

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
