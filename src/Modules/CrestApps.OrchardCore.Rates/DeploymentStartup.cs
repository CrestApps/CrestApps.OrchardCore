using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Rates.Deployments;
using CrestApps.OrchardCore.TimeTracker;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Exports work roles and rate cards with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<WorkRolesDeploymentSource, WorkRolesDeploymentStep, SummaryDeploymentStepDisplayDriver<WorkRolesDeploymentStep>>();
        services.AddDeployment<RateCardsDeploymentSource, RateCardsDeploymentStep, SummaryDeploymentStepDisplayDriver<RateCardsDeploymentStep>>();
    }
}
