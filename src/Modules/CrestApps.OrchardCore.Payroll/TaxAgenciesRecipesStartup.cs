using CrestApps.OrchardCore.Payroll.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Imports tax agencies and holidays with recipe steps.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class TaxAgenciesRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<TaxHolidaysRecipeStep>();
        services.AddRecipeExecutionStep<TaxAgenciesRecipeStep>();
    }
}
