using System.Reflection;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Shows and edits an RMM task: the settings the task and <see cref="RmmTaskViewModel"/> share by name.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class RmmTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, RmmTaskViewModel>
    where TActivity : TaskActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RmmTaskDisplayDriver<TActivity>>("Settings");

    private static readonly PropertyInfo[] _modelProperties = typeof(RmmTaskViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RmmTaskDisplayDriver(IStringLocalizer<RmmTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<RmmTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(TActivity activity, RmmTaskViewModel model)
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
    protected override void UpdateActivity(RmmTaskViewModel model, TActivity activity)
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
