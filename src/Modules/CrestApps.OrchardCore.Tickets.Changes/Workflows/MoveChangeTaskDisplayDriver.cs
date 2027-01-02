using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Shows and edits <see cref="MoveChangeTask"/>.
/// </summary>
public sealed class MoveChangeTaskDisplayDriver : ActivityDisplayDriver<MoveChangeTask, MoveChangeTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<MoveChangeTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveChangeTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoveChangeTaskDisplayDriver(IStringLocalizer<MoveChangeTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(MoveChangeTask activity, BuildEditorContext context)
        => Initialize<MoveChangeTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(MoveChangeTask activity, MoveChangeTaskViewModel model)
    {
        model.TicketId = activity.TicketId;
        model.State = activity.State;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(MoveChangeTaskViewModel model, MoveChangeTask activity)
    {
        activity.TicketId = model.TicketId?.Trim();
        activity.State = model.State;
    }
}
