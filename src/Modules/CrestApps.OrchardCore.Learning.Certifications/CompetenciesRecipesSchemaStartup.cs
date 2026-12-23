using CrestApps.OrchardCore.Learning.Certifications.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Certifications;

/// <summary>
/// Describes the competencies part to CrestApps Recipes.
/// </summary>
[Feature(CertificationsConstants.Features.Competencies)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class CompetenciesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, CompetenciesPartSchemaDefinition>();
    }
}
