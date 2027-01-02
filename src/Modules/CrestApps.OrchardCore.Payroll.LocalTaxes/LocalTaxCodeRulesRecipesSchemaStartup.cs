using CrestApps.OrchardCore.Payroll.LocalTaxes.Deployments;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes;

/// <summary>
/// Describes the local tax codes step to CrestApps Recipes.
/// </summary>
[Feature(LocalTaxesConstants.Feature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class LocalTaxCodeRulesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, LocalTaxCodeRulesRecipeStepSchema>();
        services.AddDeploymentStepSchema<LocalTaxCodeRulesDeploymentStepSchema>();
    }
}
