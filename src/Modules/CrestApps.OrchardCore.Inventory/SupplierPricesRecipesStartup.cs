using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Suppliers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Imports supplier price lists with a recipe step.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, OrchardCoreFeatureIds.RecipesCore)]
public sealed class SupplierPricesRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<SupplierPricesRecipeStep>();
}
