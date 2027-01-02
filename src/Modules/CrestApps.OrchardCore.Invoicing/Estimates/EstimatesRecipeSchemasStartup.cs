using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Invoicing.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class EstimatesRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, EstimatesRecipeStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, EstimateApprovalSettingsSchema>();
        services.AddDeploymentStepSchema<EstimatesDeploymentStepSchema>();
    }
}
