using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Shows the stock holds deployment step.
/// </summary>
internal sealed class StockHoldsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, StockHoldsDeploymentStep>
{
    private static readonly LocalizationSource _exportSource = LocalizationSource.Create<StockHoldsDeploymentStepDisplayDriver>("Export");

    internal readonly IStringLocalizer S;

    public StockHoldsDeploymentStepDisplayDriver(IStringLocalizer<StockHoldsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(StockHoldsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("StockHoldsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("StockHoldsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(StockHoldsDeploymentStep step, BuildEditorContext context)
        => View("StockHoldsDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_exportSource, "10"));
}
