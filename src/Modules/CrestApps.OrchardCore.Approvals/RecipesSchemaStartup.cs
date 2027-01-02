using OrchardCore.Settings;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Deployments;
using CrestApps.OrchardCore.Approvals.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Describes the Approvals recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ApprovalPoliciesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ApprovalRequestsRecipeStepSchema>();
        services.AddDeploymentStepSchema<ApprovalPoliciesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ApprovalRequestsDeploymentStepSchema>();
        services.AddScoped<IRecipeStep, ApprovalDelegationsRecipeStepSchema>();
        services.AddDeploymentStepSchema<ApprovalDelegationsDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, ApprovalsSettingsSchema>();
    }
}
