using CrestApps.OrchardCore.Projects.Templates;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Describes the project templates recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TemplatesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ProjectTemplatesRecipeStepSchema>();
        services.AddDeploymentStepSchema<ProjectTemplatesDeploymentStepSchema>();
    }
}
