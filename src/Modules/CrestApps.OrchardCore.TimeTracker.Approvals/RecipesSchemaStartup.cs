using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.TimeTracker.Approvals.Deployments;
using CrestApps.OrchardCore.TimeTracker.Approvals.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Describes the time approvals recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TimeApprovalsRecipeStepSchema>();
        services.AddDeploymentStepSchema<TimeApprovalsDeploymentStepSchema>();
    }
}
