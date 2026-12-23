using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Skills.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Skills;

/// <summary>
/// Describes the certificate template part to CrestApps Recipes.
/// </summary>
[Feature(SkillsConstants.Features.IssuedCertificates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class IssuedCertificatesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, CertificateTemplatePartSchemaDefinition>();
    }
}
