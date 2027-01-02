using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// The schemas of the escalation chains recipe and deployment steps.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class EscalationsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TicketEscalationChainsRecipeStepSchema>();
        services.AddDeploymentStepSchema<TicketEscalationChainsDeploymentStepSchema>();
    }
}
