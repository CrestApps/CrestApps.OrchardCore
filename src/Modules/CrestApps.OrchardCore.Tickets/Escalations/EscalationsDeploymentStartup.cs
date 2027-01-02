using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// The escalation chains deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class EscalationsDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TicketEscalationChainsDeploymentSource, TicketEscalationChainsDeploymentStep, SummaryDeploymentStepDisplayDriver<TicketEscalationChainsDeploymentStep>>();
}
