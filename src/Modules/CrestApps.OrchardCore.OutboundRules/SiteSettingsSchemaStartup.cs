using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Registers the JSON schema of the outbound rules settings, so the Recipes module can describe them.
/// </summary>
[Feature(OutboundRulesConstants.FeatureId)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SiteSettingsSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, OutboundRulesSettingsSchema>();
    }
}
