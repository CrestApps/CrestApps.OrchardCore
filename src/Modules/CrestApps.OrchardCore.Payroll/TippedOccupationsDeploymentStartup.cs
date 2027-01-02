using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Exports the occupations whose tips qualify with a deployment step.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TippedOccupationsDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<TippedOccupationsDeploymentSource, TippedOccupationsDeploymentStep, SummaryDeploymentStepDisplayDriver<TippedOccupationsDeploymentStep>>();
    }
}
