using System.Reflection;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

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
