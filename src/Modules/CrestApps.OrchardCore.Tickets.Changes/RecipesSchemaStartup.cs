using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Changes.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// Describes the Change part and the risk questionnaire to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddScoped<IContentSchemaDefinition, ChangePartSchemaDefinition>()
            .AddScoped<ISiteSettingsSchemaDefinition, ChangeRiskSettingsSchema>();
}
