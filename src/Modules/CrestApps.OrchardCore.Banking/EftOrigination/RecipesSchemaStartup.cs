using CrestApps.OrchardCore.Banking.EftOrigination.Deployments;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Recipes;
using CrestApps.OrchardCore.Banking.EftOrigination.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Describes the EFT originators recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(EftOriginationConstants.Features.EftOrigination)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IEftFormatSettingsSchema, Cpa005SettingsSchema>();
        services.AddScoped<IRecipeStep, EftOriginatorProfilesRecipeStepSchema>();
        services.AddDeploymentStepSchema<EftOriginatorProfilesDeploymentStepSchema>();
    }
}
