using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.TimeTracker.Approvals.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Exports time approvals with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<TimeApprovalsDeploymentSource, TimeApprovalsDeploymentStep, SummaryDeploymentStepDisplayDriver<TimeApprovalsDeploymentStep>>();
    }
}
