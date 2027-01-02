using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Templates;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Exports project templates with a deployment step.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TemplatesDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ProjectTemplatesDeploymentSource, ProjectTemplatesDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectTemplatesDeploymentStep>>();
    }
}
