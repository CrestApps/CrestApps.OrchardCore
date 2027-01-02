using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class EstimatesDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<EstimatesDeploymentSource, EstimatesDeploymentStep, SummaryDeploymentStepDisplayDriver<EstimatesDeploymentStep>>();
}
