using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Software;
using CrestApps.OrchardCore.Recipes.Core;
using OrchardCore.Deployment;
using CrestApps.OrchardCore.Omnichannel.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Describes the software license recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SoftwareRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, SoftwareLicensesRecipeStepSchema>();
        services.AddDeploymentStepSchema<SoftwareLicensesDeploymentStepSchema>();
    }
}
