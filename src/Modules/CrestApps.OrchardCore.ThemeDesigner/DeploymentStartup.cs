using CrestApps.OrchardCore.ThemeDesigner.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AppearanceProfilesDeploymentSource, AppearanceProfilesDeploymentStep, AppearanceProfilesDeploymentStepDriver>();
    }
}
