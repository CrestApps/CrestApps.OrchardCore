using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// The editor of the record link tasks.
/// </summary>
/// <typeparam name="TActivity">The task.</typeparam>
public sealed class RecordLinkTaskDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, RecordLinkTaskViewModel>
    where TActivity : RecordLinkTaskActivity<TActivity>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RecordLinkTaskDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkTaskDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkTaskDisplayDriver(IStringLocalizer<RecordLinkTaskDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<RecordLinkTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(TActivity activity, RecordLinkTaskViewModel model)
    {
        model.From = activity.From;
        model.To = activity.To;
        model.Kind = activity.Kind;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(RecordLinkTaskViewModel model, TActivity activity)
    {
        activity.From = model.From?.Trim();
        activity.To = model.To?.Trim();
        activity.Kind = model.Kind?.Trim();
    }
}
