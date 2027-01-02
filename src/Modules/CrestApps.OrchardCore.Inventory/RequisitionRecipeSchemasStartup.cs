using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Procurement;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Describes the requisition recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RequisitionRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, PurchaseRequisitionsRecipeStepSchema>();
        services.AddDeploymentStepSchema<PurchaseRequisitionsDeploymentStepSchema>();
    }
}
