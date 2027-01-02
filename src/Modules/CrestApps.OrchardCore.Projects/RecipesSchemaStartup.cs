using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Projects.Deployments;
using CrestApps.OrchardCore.Projects.Recipes;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Describes the Projects recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ProjectTypesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ProjectsRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ProjectTasksRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ChangeOrdersRecipeStepSchema>();
        services.AddDeploymentStepSchema<ProjectTypesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ProjectsDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ProjectTasksDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ChangeOrdersDeploymentStepSchema>();
    }
}
