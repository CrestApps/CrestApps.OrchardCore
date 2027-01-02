using CrestApps.OrchardCore.Payroll.Deployments;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Describes the state pay rules step to CrestApps Recipes.
/// </summary>
[Feature(PayrollConstants.Features.Payroll)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class PayCodeStateRulesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, PayCodeStateRulesRecipeStepSchema>();
        services.AddDeploymentStepSchema<PayCodeStateRulesDeploymentStepSchema>();
    }
}
