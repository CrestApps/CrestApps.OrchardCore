using CrestApps.OrchardCore.Payroll.Deployments;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Describes the garnishment limits step to CrestApps Recipes.
/// </summary>
[Feature(PayrollConstants.Features.Garnishments)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class GarnishmentLimitsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, GarnishmentLimitsRecipeStepSchema>();
        services.AddDeploymentStepSchema<GarnishmentLimitsDeploymentStepSchema>();
    }
}
