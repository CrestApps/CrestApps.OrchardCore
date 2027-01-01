using CrestApps.OrchardCore.Payroll.Deployments;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Describes the tipped occupations step to CrestApps Recipes.
/// </summary>
[Feature(PayrollConstants.Features.UnitedStates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TippedOccupationsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TippedOccupationsRecipeStepSchema>();
        services.AddDeploymentStepSchema<TippedOccupationsDeploymentStepSchema>();
    }
}
