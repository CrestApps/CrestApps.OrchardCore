using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Deployments;

internal sealed class StockDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, StockDeploymentStep>
{
    private static readonly LocalizationSource _stockCountsSource = LocalizationSource.Create<StockDeploymentStepDisplayDriver>("Stock counts");

    internal readonly IStringLocalizer S;

    public StockDeploymentStepDisplayDriver(IStringLocalizer<StockDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(StockDeploymentStep step, BuildDisplayContext context)
        => CombineAsync(
            View("StockDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("StockDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));

    public override IDisplayResult Edit(StockDeploymentStep step, BuildEditorContext context)
        => View("StockDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_stockCountsSource, "10"));
}
