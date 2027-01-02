using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Recipes;
using CrestApps.OrchardCore.Inventory.Suppliers;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Describes the Supplier part and the supplier price lists recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, CrestAppsRecipesConstants.Feature.Area)]
public sealed class SupplierPricesRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, SupplierPricesRecipeStepSchema>();
        services.AddDeploymentStepSchema<SupplierPricesDeploymentStepSchema>();
        services.AddScoped<IContentSchemaDefinition, SupplierPartSchemaDefinition>();
    }
}
