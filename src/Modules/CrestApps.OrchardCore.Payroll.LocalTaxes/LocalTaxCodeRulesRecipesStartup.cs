using CrestApps.OrchardCore.Payroll.LocalTaxes.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes;

/// <summary>
/// Imports how each state's local tax codes are found with a recipe step.
/// </summary>
[Feature(LocalTaxesConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class LocalTaxCodeRulesRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<LocalTaxCodeRulesRecipeStep>();
    }
}
