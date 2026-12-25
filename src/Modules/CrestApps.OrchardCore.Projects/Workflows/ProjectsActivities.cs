using System.Reflection;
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

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// An event of Projects: it has no settings and one outcome.
/// </summary>
public abstract class ProjectsEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ProjectsEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Projects"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// A task of Projects whose settings are Liquid strings.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public abstract class ProjectsTaskActivity<TActivity> : TaskActivity<TActivity>
    where TActivity : ITask
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsTaskActivity{TActivity}"/> class.
    /// </summary>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ProjectsTaskActivity(IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Projects"];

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
/// Shows a Projects event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ProjectsEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ProjectsEventActivity
{
}

/// <summary>
/// Shows and edits a Projects task: the settings the task and <see cref="ProjectsTaskViewModel"/> share by name.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class ProjectsTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, ProjectsTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<ProjectsTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(ProjectsTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProjectsTaskDisplayDriver(IStringLocalizer<ProjectsTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<ProjectsTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, ProjectsTaskViewModel model)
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
    protected override void UpdateActivity(ProjectsTaskViewModel model, TActivity activity)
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
/// The settings of the Projects tasks; each task uses the ones it has.
/// </summary>
public class ProjectsTaskViewModel
{
    /// <summary>Gets or sets the project, by id or number.</summary>
    public string Project { get; set; }

    /// <summary>Gets or sets the project task, by id or number.</summary>
    public string Task { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets a title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets a number of hours.</summary>
    public string Hours { get; set; }

    /// <summary>Gets or sets the name of a new project.</summary>
    public string ProjectName { get; set; }

    /// <summary>Gets or sets a reason.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets a template, by id or name.</summary>
    public string Template { get; set; }

    /// <summary>Gets or sets an account.</summary>
    public string Account { get; set; }

    /// <summary>Gets or sets a start day, yyyy-MM-dd.</summary>
    public string StartDate { get; set; }

    /// <summary>Gets or sets a change order, by id or number.</summary>
    public string ChangeOrder { get; set; }

    /// <summary>Gets or sets a project type, by id or name.</summary>
    public string ProjectType { get; set; }

    /// <summary>Gets or sets whether something is on: true or false.</summary>
    public string Active { get; set; }
}

/// <summary>
/// Starts a Projects event after the current unit of work.
/// </summary>
internal static class ProjectsWorkflowTrigger
{
    public static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));
}
