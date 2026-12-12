using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AgenticCommerce.Deployments;

/// <summary>
/// Shows the AI agent platforms step in the list of steps a deployment plan can add, and in the plan itself.
/// The step has no options, so it has nothing to edit.
/// </summary>
internal sealed class AgentPlatformsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, AgentPlatformsDeploymentStep>
{
    public override IDisplayResult Display(AgentPlatformsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("AgentPlatformsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("AgentPlatformsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));
}
