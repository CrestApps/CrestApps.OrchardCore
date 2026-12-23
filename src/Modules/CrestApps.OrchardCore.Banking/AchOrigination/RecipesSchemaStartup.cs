using CrestApps.OrchardCore.Banking.AchOrigination.Deployments;
using CrestApps.OrchardCore.Banking.AchOrigination.Recipes;
using CrestApps.OrchardCore.Banking.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Describes the ACH Origination recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(AchOriginationConstants.Features.AchOrigination)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AchOriginatorProfilesRecipeStepSchema>();
        services.AddDeploymentStepSchema<AchOriginatorProfilesDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, AchOriginationSettingsSchema>();
    }
}
