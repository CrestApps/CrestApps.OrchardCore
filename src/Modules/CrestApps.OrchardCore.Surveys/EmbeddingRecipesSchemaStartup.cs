using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Surveys.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys;

/// <summary>
/// Describes the part that shows a survey to CrestApps Recipes.
/// </summary>
[Feature(SurveysConstants.Features.Embedding)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class EmbeddingRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, SurveyPartSchemaDefinition>();
    }
}
