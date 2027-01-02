using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The RecurringTicketSchedules recipe step.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecurringRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<RecurringTicketSchedulesRecipeStep>();
}
