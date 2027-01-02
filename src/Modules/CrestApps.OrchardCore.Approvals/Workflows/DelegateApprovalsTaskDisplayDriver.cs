using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Users;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// The editor of <see cref="DelegateApprovalsTask"/>.
/// </summary>
public sealed class DelegateApprovalsTaskDisplayDriver : ActivityDisplayDriver<DelegateApprovalsTask, DelegateApprovalsTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<DelegateApprovalsTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DelegateApprovalsTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DelegateApprovalsTaskDisplayDriver(IStringLocalizer<DelegateApprovalsTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(DelegateApprovalsTask activity, BuildEditorContext context)
        => Initialize<DelegateApprovalsTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(DelegateApprovalsTask activity, DelegateApprovalsTaskViewModel model)
    {
        model.Approver = activity.Approver;
        model.Delegate = activity.Delegate;
        model.StartsOn = activity.StartsOn;
        model.EndsOn = activity.EndsOn;
        model.Types = activity.Types;
        model.Note = activity.Note;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(DelegateApprovalsTaskViewModel model, DelegateApprovalsTask activity)
    {
        activity.Approver = model.Approver?.Trim();
        activity.Delegate = model.Delegate?.Trim();
        activity.StartsOn = model.StartsOn?.Trim();
        activity.EndsOn = model.EndsOn?.Trim();
        activity.Types = model.Types?.Trim();
        activity.Note = model.Note?.Trim();
    }
}
