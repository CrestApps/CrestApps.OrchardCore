using System.Reflection;
using CrestApps.OrchardCore.FollowUps.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

/// <summary>
/// The editor of a follow-up task: copies the task's Liquid fields to and from <see cref="FollowUpTaskViewModel"/>.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class FollowUpTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, FollowUpTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly PropertyInfo[] _modelProperties = typeof(FollowUpTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    /// <inheritdoc />
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<FollowUpTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.Settings, "10"));

    /// <inheritdoc />
    protected override void EditActivity(TActivity activity, FollowUpTaskViewModel model)
    {
        foreach (var property in _modelProperties)
        {
            if (typeof(TActivity).GetProperty(property.Name, typeof(string)) is { } source)
            {
                property.SetValue(model, source.GetValue(activity));
            }
        }
    }

    /// <inheritdoc />
    protected override void UpdateActivity(FollowUpTaskViewModel model, TActivity activity)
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
