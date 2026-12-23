using CrestApps.OrchardCore.Classifieds.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Classifieds;

/// <summary>
/// Describes the posted listing parts to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, ClassifiedPartSchemaDefinition>();
        services.AddScoped<IContentSchemaDefinition, ClassifiedUpgradePartSchemaDefinition>();
    }
}
