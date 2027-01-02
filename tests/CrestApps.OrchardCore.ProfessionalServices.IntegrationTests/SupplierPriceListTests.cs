using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Supplier price lists on a real tenant: a price list imported with the <c>SupplierPrices</c> recipe
/// step prices the purchase order made from a requisition whose line names no supplier: the supplier with the valid
/// price is picked, the quantity break applies and the stock is expected after the price's lead time.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class SupplierPriceListTests
{
    private readonly ProfessionalServicesTestHost _host;

    public SupplierPriceListTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task RecipePriceList_PricesThePurchaseOrderFromRequisitions()
    {
        // Arrange: a router, a supplier account in dollars, its price list from the recipe step (250 each, 230 from
        // five units in 3 days), and a submitted requisition for six routers without a supplier.
        var tenant = await _host.CreateTenantAsync([.. ProcurementHost.Features, AccountsConstants.Feature]);
        var (stockItemId, _) = await ProcurementHost.AddRouterAsync(_host, tenant);
        var supplierId = await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = "Northwind Traders";
            account.Alter<SupplierPart>(part =>
            {
                part.IsSupplier = true;
                part.Currency = "USD";
                part.LeadTimeDays = 10;
            });
            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });
        var errors = await _host.InTenantAsync(tenant, async services =>
        {
            var context = new RecipeExecutionContext
            {
                Name = InventoryConstants.SupplierPricesRecipeStep,
                Step = new JsonObject
                {
                    ["name"] = InventoryConstants.SupplierPricesRecipeStep,
                    ["PriceLists"] = new JsonArray(new JsonObject
                    {
                        ["SupplierAccountId"] = supplierId,
                        ["Currency"] = "USD",
                        ["Prices"] = new JsonArray(
                            new JsonObject { ["Sku"] = "RTR-100", ["UnitCost"] = 250 },
                            new JsonObject { ["Sku"] = "RTR-100", ["MinQuantity"] = 5, ["UnitCost"] = 230, ["LeadTimeDays"] = 3 }),
                    }),
                },
            };

            foreach (var handler in services.GetServices<IRecipeStepHandler>())
            {
                await handler.ExecuteAsync(context);
            }

            return context.Errors;
        });
        var requisitionId = await _host.InTenantAsync(tenant, async services =>
        {
            var requisitions = services.GetRequiredService<PurchaseRequisitionManager>();
            var requisition = await requisitions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            requisition.Title = "Branch office";
            requisition.Status = PurchaseRequisitionStatus.Submitted;
            requisition.Currency = "USD";
            requisition.Lines = [new PurchaseRequisitionLine { StockItemId = stockItemId, Quantity = 6, UnitCost = 260m }];
            await requisitions.CreateAsync(requisition, TestContext.Current.CancellationToken);

            return requisition.ItemId;
        });

        // Act
        var orderId = await ProcurementHost.OrderAsync(_host, tenant, requisitionId);

        // Assert
        Assert.Empty(errors);

        var (order, today) = await _host.InTenantAsync(tenant, async services => (
            await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken),
            services.GetRequiredService<IClock>().UtcNow.Date));

        Assert.Equal((supplierId, "Northwind Traders"), (order.SupplierAccountId, order.Supplier));
        Assert.Equal(230m, Assert.Single(order.Lines).UnitCost);
        Assert.Equal(DateTime.SpecifyKind(today.AddDays(3).AddHours(12), DateTimeKind.Utc), order.ExpectedUtc);
    }
}
