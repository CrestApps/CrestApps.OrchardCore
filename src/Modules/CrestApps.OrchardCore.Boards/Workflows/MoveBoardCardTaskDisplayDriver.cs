using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// The editor of <see cref="MoveBoardCardTask"/>.
/// </summary>
public sealed class MoveBoardCardTaskDisplayDriver : ActivityDisplayDriver<MoveBoardCardTask, MoveBoardCardTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<MoveBoardCardTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveBoardCardTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoveBoardCardTaskDisplayDriver(IStringLocalizer<MoveBoardCardTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(MoveBoardCardTask activity, BuildEditorContext context)
        => Initialize<MoveBoardCardTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(MoveBoardCardTask activity, MoveBoardCardTaskViewModel model)
    {
        model.BoardId = activity.BoardId;
        model.CardId = activity.CardId;
        model.Column = activity.Column;
        model.StatusId = activity.StatusId;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(MoveBoardCardTaskViewModel model, MoveBoardCardTask activity)
    {
        activity.BoardId = model.BoardId?.Trim();
        activity.CardId = model.CardId?.Trim();
        activity.Column = model.Column?.Trim();
        activity.StatusId = model.StatusId?.Trim();
    }
}
