using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Exports tax agencies and holidays with deployment steps.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TaxAgenciesDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<TaxHolidaysDeploymentSource, TaxHolidaysDeploymentStep, SummaryDeploymentStepDisplayDriver<TaxHolidaysDeploymentStep>>();
        services.AddDeployment<TaxAgenciesDeploymentSource, TaxAgenciesDeploymentStep, SummaryDeploymentStepDisplayDriver<TaxAgenciesDeploymentStep>>();
    }
}
