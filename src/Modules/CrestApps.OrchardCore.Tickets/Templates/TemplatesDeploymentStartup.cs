using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The ticket templates deployment step.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TemplatesDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TicketTemplatesDeploymentSource, TicketTemplatesDeploymentStep, SummaryDeploymentStepDisplayDriver<TicketTemplatesDeploymentStep>>();
}
