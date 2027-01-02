using CrestApps.OrchardCore.Payroll.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Imports the layouts of the agencies' files with a recipe step.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class PayrollFileLayoutsRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<PayrollFileLayoutsRecipeStep>();
    }
}
