using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Portability;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Exports AI suggestions with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<AISuggestionsDeploymentSource, AISuggestionsDeploymentStep, SummaryDeploymentStepDisplayDriver<AISuggestionsDeploymentStep>>();
}
