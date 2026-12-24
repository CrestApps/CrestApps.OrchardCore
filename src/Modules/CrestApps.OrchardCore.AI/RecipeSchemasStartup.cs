using CrestApps.OrchardCore.AI.Deployments.Steps;
using CrestApps.OrchardCore.AI.Recipes.Schemas;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Registers the JSON schemas of the AI profile, profile template, deployment and provider connection recipe steps,
/// so the Recipes module can describe them.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AIProfileRecipeStep>();
        services.AddScoped<IRecipeStep, CreateAIProfileFromTemplateRecipeStep>();
        services.AddScoped<IRecipeStep, AIProfileTemplateRecipeStep>();
        services.AddScoped<IRecipeStep, AIDeploymentRecipeStep>();
        services.AddScoped<IRecipeStep, DeleteAIDeploymentsRecipeStep>();
        services.AddScoped<IRecipeStep, AIProviderConnectionsRecipeStep>();
        services.AddRecordsDeploymentStepSchema(nameof(AIDeploymentDeploymentStep), "AI deployments", "Exports AI deployments.", nameof(AIDeploymentDeploymentStep.DeploymentNames));
        services.AddRecordsDeploymentStepSchema(nameof(AIProfileDeploymentStep), "AI profiles", "Exports AI profiles.", nameof(AIProfileDeploymentStep.ProfileNames));
        services.AddRecordsDeploymentStepSchema(nameof(AIProfileTemplateDeploymentStep), "AI profile templates", "Exports AI profile templates.", nameof(AIProfileTemplateDeploymentStep.TemplateNames));
        services.AddRecordsDeploymentStepSchema(nameof(AIProviderConnectionDeploymentStep), "AI provider connections", "Exports AI provider connections, without their credentials.", nameof(AIProviderConnectionDeploymentStep.ConnectionIds));
        services.AddRecordsDeploymentStepSchema(nameof(DeleteAIDeploymentDeploymentStep), "Delete AI deployments", "Writes a DeleteAIDeployments recipe step that deletes AI deployments on the target site.", nameof(DeleteAIDeploymentDeploymentStep.DeploymentNames));
    }
}
