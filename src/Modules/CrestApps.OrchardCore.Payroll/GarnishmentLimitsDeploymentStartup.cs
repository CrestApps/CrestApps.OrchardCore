using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Exports the limits of garnishment orders with a deployment step.
/// </summary>
[Feature(PayrollConstants.Features.Garnishments)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class GarnishmentLimitsDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<GarnishmentLimitsDeploymentSource, GarnishmentLimitsDeploymentStep, SummaryDeploymentStepDisplayDriver<GarnishmentLimitsDeploymentStep>>();
    }
}
