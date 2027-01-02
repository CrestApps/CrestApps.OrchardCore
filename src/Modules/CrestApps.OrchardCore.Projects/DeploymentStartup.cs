using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Projects.Deployments;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Exports projects, tasks and types with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ProjectTypesDeploymentSource, ProjectTypesDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectTypesDeploymentStep>>();
        services.AddDeployment<ProjectsDeploymentSource, ProjectsDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectsDeploymentStep>>();
        services.AddDeployment<ProjectTasksDeploymentSource, ProjectTasksDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectTasksDeploymentStep>>();
        services.AddDeployment<ChangeOrdersDeploymentSource, ChangeOrdersDeploymentStep, SummaryDeploymentStepDisplayDriver<ChangeOrdersDeploymentStep>>();
    }
}
