using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The schemas of the ticket templates recipe and deployment steps.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TemplatesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TicketTemplatesRecipeStepSchema>();
        services.AddDeploymentStepSchema<TicketTemplatesDeploymentStepSchema>();
    }
}
