using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Webhooks.Deployments;

/// <summary>
/// Shows the webhook subscriptions step in the list of steps a deployment plan can add, and in the plan itself.
/// The step has no options, so it has nothing to edit.
/// </summary>
internal sealed class WebhookSubscriptionsDeploymentStepDisplayDriver : DisplayDriver<DeploymentStep, WebhookSubscriptionsDeploymentStep>
{
    public override IDisplayResult Display(WebhookSubscriptionsDeploymentStep step, BuildDisplayContext context)
        => Combine(
            View("WebhookSubscriptionsDeploymentStep_Summary", step).Location("Summary", "Content"),
            View("WebhookSubscriptionsDeploymentStep_Thumbnail", step).Location("Thumbnail", "Content"));
}
