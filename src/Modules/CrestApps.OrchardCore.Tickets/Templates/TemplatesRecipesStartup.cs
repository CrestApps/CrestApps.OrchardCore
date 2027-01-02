using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The TicketTemplates recipe step.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class TemplatesRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<TicketTemplatesRecipeStep>();
}
