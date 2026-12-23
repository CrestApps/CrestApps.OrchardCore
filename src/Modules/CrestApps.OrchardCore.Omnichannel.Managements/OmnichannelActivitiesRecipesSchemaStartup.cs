using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Managements.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements;

/// <summary>
/// Describes the activity subject part and its settings to CrestApps Recipes.
/// </summary>
[Feature(OmnichannelConstants.Features.Activities)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class OmnichannelActivitiesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, OmnichannelSubjectPartSchemaDefinition>();
    }
}
