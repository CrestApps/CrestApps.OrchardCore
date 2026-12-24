using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Seo.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Seo;

/// <summary>
/// Registers the JSON schemas of the Advanced SEO site settings and parts, so CrestApps Recipes describes them in the
/// <c>Settings</c> step.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SiteSettingsSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, StructuredDataSettingsSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, LlmsTxtSettingsSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, AICrawlerSettingsSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, SeoAuditSettingsSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, IndexNowSettingsSchema>();
        services.AddScoped<IContentSchemaDefinition, SchemaOrgPartSchemaDefinition>();
        services.AddScoped<IContentSchemaDefinition, SearchOptimizationPartSchemaDefinition>();
    }
}
