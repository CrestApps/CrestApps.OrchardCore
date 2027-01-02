using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Shows and edits <see cref="SetTicketEmailAddressEnabledTask"/>.
/// </summary>
public sealed class SetTicketEmailAddressEnabledTaskDisplayDriver : ActivityDisplayDriver<SetTicketEmailAddressEnabledTask, SetTicketEmailAddressEnabledTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<SetTicketEmailAddressEnabledTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetTicketEmailAddressEnabledTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SetTicketEmailAddressEnabledTaskDisplayDriver(IStringLocalizer<SetTicketEmailAddressEnabledTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(SetTicketEmailAddressEnabledTask activity, BuildEditorContext context)
        => Initialize<SetTicketEmailAddressEnabledTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(SetTicketEmailAddressEnabledTask activity, SetTicketEmailAddressEnabledTaskViewModel model)
    {
        model.Mapping = activity.Mapping;
        model.Enabled = activity.Enabled;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(SetTicketEmailAddressEnabledTaskViewModel model, SetTicketEmailAddressEnabledTask activity)
    {
        activity.Mapping = model.Mapping?.Trim();
        activity.Enabled = model.Enabled?.Trim();
    }
}
