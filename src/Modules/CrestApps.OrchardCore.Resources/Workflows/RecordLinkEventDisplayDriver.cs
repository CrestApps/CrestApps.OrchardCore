using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// Displays a record link event in the workflow editor.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class RecordLinkEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, RecordLinkEventViewModel>
    where TActivity : RecordLinkEventActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RecordLinkEventDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkEventDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkEventDisplayDriver(IStringLocalizer<RecordLinkEventDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<RecordLinkEventViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(TActivity activity, RecordLinkEventViewModel model)
    {
        model.LinkKind = activity.LinkKind;
        model.RecordKind = activity.RecordKind;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(RecordLinkEventViewModel model, TActivity activity)
    {
        activity.LinkKind = string.IsNullOrWhiteSpace(model.LinkKind) ? null : model.LinkKind.Trim();
        activity.RecordKind = string.IsNullOrWhiteSpace(model.RecordKind) ? null : model.RecordKind.Trim();
    }
}
