using CrestApps.OrchardCore.Projects.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Imports projects, tasks and types with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ProjectTypesRecipeStep>();
        services.AddRecipeExecutionStep<ProjectsRecipeStep>();
        services.AddRecipeExecutionStep<ProjectTasksRecipeStep>();
        services.AddRecipeExecutionStep<ChangeOrdersRecipeStep>();
    }
}
