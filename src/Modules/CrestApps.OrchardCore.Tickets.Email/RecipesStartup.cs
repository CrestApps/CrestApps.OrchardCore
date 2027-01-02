using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// Imports the e-mail address mappings with a recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<TicketEmailAddressesRecipeStep>();
}
