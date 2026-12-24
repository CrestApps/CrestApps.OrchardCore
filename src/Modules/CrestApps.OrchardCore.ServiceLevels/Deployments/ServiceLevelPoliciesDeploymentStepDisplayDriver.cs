using Microsoft.Extensions.Localization;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ServiceLevels.Deployments;

internal sealed class ServiceLevelPoliciesDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, ServiceLevelPoliciesDeploymentStep>
{
    private static readonly LocalizationSource _serviceLevelPoliciesSource = LocalizationSource.Create<ServiceLevelPoliciesDeploymentStepDisplayDriver>("Service level policies");

    internal readonly IStringLocalizer S;

    public ServiceLevelPoliciesDeploymentStepDisplayDriver(IStringLocalizer<ServiceLevelPoliciesDeploymentStepDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Display(ServiceLevelPoliciesDeploymentStep step, BuildDisplayContext context)
    {
        return Combine(
            View("ServiceLevelPoliciesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("ServiceLevelPoliciesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));
    }

    public override IDisplayResult Edit(ServiceLevelPoliciesDeploymentStep step, BuildEditorContext context)
        => View("ServiceLevelPoliciesDeploymentStep_Fields_Edit", step)
            .Location(l => l.Zone("Content", "1").Card(_serviceLevelPoliciesSource, "10"));
}
