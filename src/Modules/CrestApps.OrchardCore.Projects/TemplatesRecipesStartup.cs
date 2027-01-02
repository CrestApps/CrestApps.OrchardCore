using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Templates;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Imports project templates with a recipe step.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class TemplatesRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ProjectTemplatesRecipeStep>();
    }
}
