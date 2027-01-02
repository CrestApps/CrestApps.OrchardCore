using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Shows the serial numbers deployment step.
/// </summary>
internal sealed class TrackedUnitsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, TrackedUnitsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<TrackedUnitsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public TrackedUnitsDeploymentStepDisplayDriver(IStringLocalizer<TrackedUnitsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(TrackedUnitsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("TrackedUnitsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("TrackedUnitsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(TrackedUnitsDeploymentStep step, BuildEditorContext context)
        => View("TrackedUnitsDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}
