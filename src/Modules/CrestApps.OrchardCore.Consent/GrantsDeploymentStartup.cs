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
/// Registers the deployment step that exports the consents.
/// </summary>
[Feature(ConsentConstants.Features.Grants)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class GrantsDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ConsentGrantsDeploymentSource, ConsentGrantsDeploymentStep, SummaryDeploymentStepDisplayDriver<ConsentGrantsDeploymentStep>>();
    }
}
