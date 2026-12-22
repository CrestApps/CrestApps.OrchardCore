using CrestApps.OrchardCore.FollowUps.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

/// <summary>
/// The editor of <see cref="FollowUpDueEvent"/>.
/// </summary>
public sealed class FollowUpDueEventDisplayDriver : ActivityDisplayDriver<FollowUpDueEvent, FollowUpDueEventViewModel>
{
    /// <inheritdoc/>
    public override IDisplayResult Edit(FollowUpDueEvent activity, BuildEditorContext context)
        => Initialize<FollowUpDueEventViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.Settings, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(FollowUpDueEvent activity, FollowUpDueEventViewModel model)
        => model.FollowUpKind = activity.FollowUpKind;

    /// <inheritdoc/>
    protected override void UpdateActivity(FollowUpDueEventViewModel model, FollowUpDueEvent activity)
        => activity.FollowUpKind = string.IsNullOrWhiteSpace(model.FollowUpKind) ? null : model.FollowUpKind.Trim();
}
