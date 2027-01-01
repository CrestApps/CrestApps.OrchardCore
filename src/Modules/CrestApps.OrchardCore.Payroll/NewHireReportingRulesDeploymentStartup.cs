using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Exports the days to report a new hire with a deployment step.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class NewHireReportingRulesDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<NewHireReportingRulesDeploymentSource, NewHireReportingRulesDeploymentStep, SummaryDeploymentStepDisplayDriver<NewHireReportingRulesDeploymentStep>>();
    }
}
