using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Exports the pay a state counts differently with a deployment step.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class PayCodeStateRulesDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<PayCodeStateRulesDeploymentSource, PayCodeStateRulesDeploymentStep, SummaryDeploymentStepDisplayDriver<PayCodeStateRulesDeploymentStep>>();
    }
}
