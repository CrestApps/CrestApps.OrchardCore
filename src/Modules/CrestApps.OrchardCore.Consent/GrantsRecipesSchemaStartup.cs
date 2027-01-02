using CrestApps.OrchardCore.Consent.ContentTransfer;
using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Deployments;
using CrestApps.OrchardCore.Consent.Drivers;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Migrations;
using CrestApps.OrchardCore.Consent.Recipes;
using CrestApps.OrchardCore.Consent.Services;
using CrestApps.OrchardCore.Consent.ViewModels;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// Describes the consents' recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(ConsentConstants.Features.Grants)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class GrantsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ConsentGrantsRecipeStep>();
        services.AddDeploymentStepSchema<ConsentGrantsDeploymentStepSchema>();
    }
}
