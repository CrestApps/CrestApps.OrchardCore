using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Display;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Shows and edits <see cref="AssignSoftwareLicenseTask"/>.
/// </summary>
public sealed class AssignSoftwareLicenseTaskDisplayDriver : ActivityDisplayDriver<AssignSoftwareLicenseTask, AssignSoftwareLicenseTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<AssignSoftwareLicenseTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssignSoftwareLicenseTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssignSoftwareLicenseTaskDisplayDriver(IStringLocalizer<AssignSoftwareLicenseTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(AssignSoftwareLicenseTask activity, BuildEditorContext context)
        => Initialize<AssignSoftwareLicenseTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(AssignSoftwareLicenseTask activity, AssignSoftwareLicenseTaskViewModel model)
    {
        model.LicenseId = activity.LicenseId;
        model.AssetId = activity.AssetId;
        model.Remove = activity.Remove;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(AssignSoftwareLicenseTaskViewModel model, AssignSoftwareLicenseTask activity)
    {
        activity.LicenseId = model.LicenseId?.Trim();
        activity.AssetId = model.AssetId?.Trim();
        activity.Remove = model.Remove;
    }
}
