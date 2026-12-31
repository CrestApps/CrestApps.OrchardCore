using CrestApps.OrchardCore.ThemeDesigner.Recipes;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.ThemeDesigner;

[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ThemeProfileImporter>();
        services.AddRecipeExecutionStep<AppearanceProfilesStep>();
    }
}
