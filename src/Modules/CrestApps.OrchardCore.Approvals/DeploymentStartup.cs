using CrestApps.OrchardCore.Core.Deployments;
using OrchardCore.Settings;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Exports approval policies and (opt-in) approval requests with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ApprovalPoliciesDeploymentSource, ApprovalPoliciesDeploymentStep, ApprovalPoliciesDeploymentStepDisplayDriver>();
        services.AddDeployment<ApprovalRequestsDeploymentSource, ApprovalRequestsDeploymentStep, ApprovalRequestsDeploymentStepDisplayDriver>();
        services.AddDeployment<ApprovalDelegationsDeploymentSource, ApprovalDelegationsDeploymentStep, SummaryDeploymentStepDisplayDriver<ApprovalDelegationsDeploymentStep>>();
    }
}
