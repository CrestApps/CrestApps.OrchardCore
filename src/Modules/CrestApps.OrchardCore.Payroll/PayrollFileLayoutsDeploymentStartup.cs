using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Exports the layouts of the agencies' files with a deployment step.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class PayrollFileLayoutsDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<PayrollFileLayoutsDeploymentSource, PayrollFileLayoutsDeploymentStep, SummaryDeploymentStepDisplayDriver<PayrollFileLayoutsDeploymentStep>>();
    }
}
