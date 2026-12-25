using CrestApps.OrchardCore.Tickets.Changes.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// Describes the Change part and the risk questionnaire to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, ChangeRiskSettingsSchema>();
        services.AddScoped<IContentSchemaDefinition, ChangePartSchemaDefinition>();
    }
}
