using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The recurring tickets deployment step.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class RecurringDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<RecurringTicketSchedulesDeploymentSource, RecurringTicketSchedulesDeploymentStep, SummaryDeploymentStepDisplayDriver<RecurringTicketSchedulesDeploymentStep>>();
}
