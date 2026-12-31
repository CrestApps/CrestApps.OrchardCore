using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.TaxBandits.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TaxBandits;

/// <summary>
/// Describes the TaxBandits settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, TaxBanditsSettingsSchema>();
    }
}
