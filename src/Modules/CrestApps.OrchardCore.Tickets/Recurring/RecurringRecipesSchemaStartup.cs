using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The schemas of the recurring tickets recipe and deployment steps.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecurringRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, RecurringTicketSchedulesRecipeStepSchema>();
        services.AddDeploymentStepSchema<RecurringTicketSchedulesDeploymentStepSchema>();
    }
}
