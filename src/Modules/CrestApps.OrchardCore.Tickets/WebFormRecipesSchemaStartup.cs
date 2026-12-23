using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// Describes the ticket form part to CrestApps Recipes.
/// </summary>
[Feature(TicketsConstants.Features.WebForm)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class WebFormRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, TicketFormPartSchemaDefinition>();
    }
}
