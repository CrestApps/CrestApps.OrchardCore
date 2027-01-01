using CrestApps.OrchardCore.Payroll.Deployments;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Describes the tax agency and holiday steps to CrestApps Recipes.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TaxAgenciesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TaxHolidaysRecipeStepSchema>();
        services.AddScoped<IRecipeStep, TaxAgenciesRecipeStepSchema>();
        services.AddDeploymentStepSchema<TaxHolidaysDeploymentStepSchema>();
        services.AddDeploymentStepSchema<TaxAgenciesDeploymentStepSchema>();
    }
}
