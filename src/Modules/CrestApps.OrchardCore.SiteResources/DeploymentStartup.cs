using CrestApps.OrchardCore.SiteResources.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteResources;

[Feature(SiteResourcesConstants.Features.Core)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<SiteResourcesDeploymentSource, SiteResourcesDeploymentStep>();
    }
}
