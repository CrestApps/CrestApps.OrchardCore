using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes;

/// <summary>
/// Exports how each state's local tax codes are found with a deployment step.
/// </summary>
[Feature(LocalTaxesConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class LocalTaxCodeRulesDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<LocalTaxCodeRulesDeploymentSource, LocalTaxCodeRulesDeploymentStep, SummaryDeploymentStepDisplayDriver<LocalTaxCodeRulesDeploymentStep>>();
    }
}
