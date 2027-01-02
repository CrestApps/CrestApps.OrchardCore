using CrestApps.OrchardCore.Payroll.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Imports the days to report a new hire with a recipe step.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class NewHireReportingRulesRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<NewHireReportingRulesRecipeStep>();
    }
}
