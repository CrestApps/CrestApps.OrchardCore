using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Exports the billing posting rules with a deployment step.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class BillingReviewDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<BillingPostingRulesDeploymentSource, BillingPostingRulesDeploymentStep, SummaryDeploymentStepDisplayDriver<BillingPostingRulesDeploymentStep>>();
}
