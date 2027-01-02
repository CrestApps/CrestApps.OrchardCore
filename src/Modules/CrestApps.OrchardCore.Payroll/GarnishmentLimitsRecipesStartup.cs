using CrestApps.OrchardCore.Payroll.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Imports the limits of garnishment orders with a recipe step.
/// </summary>
[Feature(PayrollConstants.Features.Garnishments)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class GarnishmentLimitsRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<GarnishmentLimitsRecipeStep>();
    }
}
