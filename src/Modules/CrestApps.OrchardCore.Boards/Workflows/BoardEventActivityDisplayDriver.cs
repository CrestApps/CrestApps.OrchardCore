using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// Displays a Boards workflow event in the workflow editor.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class BoardEventActivityDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, BoardEventViewModel>
    where TActivity : BoardEventActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<BoardEventActivityDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardEventActivityDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardEventActivityDisplayDriver(IStringLocalizer<BoardEventActivityDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<BoardEventViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(TActivity activity, BoardEventViewModel model)
        => model.Source = activity.Source;

    /// <inheritdoc />
    protected override void UpdateActivity(BoardEventViewModel model, TActivity activity)
        => activity.Source = string.IsNullOrWhiteSpace(model.Source) ? null : model.Source.Trim();
}
