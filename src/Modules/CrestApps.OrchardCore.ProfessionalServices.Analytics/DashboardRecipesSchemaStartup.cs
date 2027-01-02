using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// Describes the professional services insights widget to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.AdminDashboard)]
public sealed class DashboardRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IContentSchemaDefinition, ProfessionalServicesInsightsWidgetPartSchemaDefinition>();
}
