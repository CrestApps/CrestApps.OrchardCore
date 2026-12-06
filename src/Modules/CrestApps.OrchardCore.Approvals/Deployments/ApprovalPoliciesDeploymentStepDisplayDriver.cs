using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Approvals.Deployments;

/// <summary>
/// Shows the approval policies step in the list of available steps and in a plan.
/// </summary>
internal sealed class ApprovalPoliciesDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, ApprovalPoliciesDeploymentStep>
{
    public override Task<IDisplayResult> DisplayAsync(ApprovalPoliciesDeploymentStep step, BuildDisplayContext context)
    {
        return CombineAsync(
            View("ApprovalPoliciesDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("ApprovalPoliciesDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));
    }
}
