using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// Exports the e-mail address mappings with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TicketEmailAddressesDeploymentSource, TicketEmailAddressesDeploymentStep, TicketEmailAddressesDeploymentStepDisplayDriver>();
}
