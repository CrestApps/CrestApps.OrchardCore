using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Resources.Deployments;
using CrestApps.OrchardCore.Resources.Recipes;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Resources;

/// <summary>
/// Describes the record links recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecordLinkRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, RecordLinksRecipeStepSchema>();
        services.AddDeploymentStepSchema<RecordLinksDeploymentStepSchema>();
    }
}
