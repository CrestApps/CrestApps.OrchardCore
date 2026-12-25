using System.Reflection;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// An event of Resource Planning: it has no settings and one outcome.
/// </summary>
public abstract class ResourcePlanningEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ResourcePlanningEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Resource planning"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// A task of Resource Planning whose settings are Liquid strings.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class ResourcePlanningTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ResourcePlanningTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Resource planning"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <summary>
    /// Evaluates a Liquid setting.
    /// </summary>
    /// <param name="expression">The setting.</param>
    /// <param name="workflowContext">The workflow.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when empty.</returns>
    protected async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }
}

/// <summary>
/// Shows a Resource Planning event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ResourcePlanningEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ResourcePlanningEventActivity
{
}

/// <summary>
/// Shows and edits a Resource Planning task: the settings the task and <see cref="ResourcePlanningTaskViewModel"/>
/// share by name.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class ResourcePlanningTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, ResourcePlanningTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<ResourcePlanningTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(ResourcePlanningTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ResourcePlanningTaskDisplayDriver(IStringLocalizer<ResourcePlanningTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<ResourcePlanningTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, ResourcePlanningTaskViewModel model)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { } source)
            {
                property.SetValue(model, source.GetValue(activity));
            }
        }
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(ResourcePlanningTaskViewModel model, TActivity activity)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { CanWrite: true } target)
            {
                target.SetValue(activity, property.GetValue(model));
            }
        }
    }
}

/// <summary>
/// The settings of the Resource Planning tasks; each task uses the ones it has.
/// </summary>
public class ResourcePlanningTaskViewModel
{
    /// <summary>Gets or sets a staff member, by id.</summary>
    public string StaffMember { get; set; }

    /// <summary>Gets or sets a number of hours.</summary>
    public string Hours { get; set; }

    /// <summary>Gets or sets whether hours are per day or per week: Day or Week.</summary>
    public string Per { get; set; }

    /// <summary>Gets or sets a work item, as Kind:Id.</summary>
    public string WorkItem { get; set; }

    /// <summary>Gets or sets a work role, by id.</summary>
    public string WorkRole { get; set; }

    /// <summary>Gets or sets an allocation, by id.</summary>
    public string Allocation { get; set; }

    /// <summary>Gets or sets a kind: Soft or Hard.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets a first day, yyyy-MM-dd.</summary>
    public string StartDate { get; set; }

    /// <summary>Gets or sets a last day, yyyy-MM-dd.</summary>
    public string EndDate { get; set; }

    /// <summary>Gets or sets a reason.</summary>
    public string Reason { get; set; }
}

/// <summary>
/// Starts a Resource Planning event after the current unit of work.
/// </summary>
internal static class ResourcePlanningWorkflowTrigger
{
    public static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));
}

/// <summary>
/// Describes a Resource Planning event, which has no settings, to CrestApps Recipes.
/// </summary>
internal abstract class ResourcePlanningEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Resource Planning";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes a Resource Planning task to CrestApps Recipes.
/// </summary>
internal abstract class ResourcePlanningTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Resource Planning";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}
