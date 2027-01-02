using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Projects.Workflows;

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
