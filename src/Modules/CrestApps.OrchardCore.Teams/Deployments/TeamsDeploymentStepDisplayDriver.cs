using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Teams.Deployments;

internal sealed class TeamsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, TeamsDeploymentStep>
{
    private static readonly LocalizationSource _teamsSource = LocalizationSource.Create<TeamsDeploymentStepDisplayDriver>("Teams");

    internal readonly IStringLocalizer S;

    public TeamsDeploymentStepDisplayDriver(IStringLocalizer<TeamsDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(TeamsDeploymentStep step, BuildDisplayContext context)
    {
        return CombineAsync(
            View("TeamsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("TeamsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));
    }

    public override IDisplayResult Edit(TeamsDeploymentStep step, BuildEditorContext context)
    {
        return View("TeamsDeploymentStep_Fields_Edit", step).Location(l => l.Zone("Content", "1").Card(_teamsSource, "10"));
    }
}
