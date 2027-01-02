using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The currency of a purchase order on a real tenant with an approval policy for orders over 1,000 dollars: an order made
/// from a requisition without a currency is in the site's currency, so the policy holds it, and an order in a currency
/// nobody knows isn't ordered.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class PurchaseOrderCurrencyTests
{
    private static readonly string[] _features = [.. ProcurementHost.Features, ApprovalsConstants.Features.Approvals];

    private readonly ProfessionalServicesTestHost _host;

    public PurchaseOrderCurrencyTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task OrderOfARequisitionWithoutACurrency_NeedsTheApprovalOfItsAmount()
    {
        // Arrange: a submitted requisition of 50,000 that names no currency.
        var tenant = await _host.CreateTenantAsync(_features);
        await AddPolicyAsync(tenant);
        var orderId = await OrderFromRequisitionAsync(tenant);

        // Act
        var outcome = await MarkOrderedAsync(tenant, orderId);
        var order = await FindAsync(tenant, orderId);

        // Assert
        Assert.Equal(PurchaseOrderOrderingOutcome.PendingApproval, outcome);
        Assert.Equal((PurchaseOrderStatus.PendingApproval, "USD"), (order.Status, order.Currency));
    }

    [Fact]
    public async Task OrderInAnUnknownCurrency_IsNotOrdered()
    {
        // Arrange: an order whose currency was changed to a code nobody knows, which no policy of a currency matches.
        var tenant = await _host.CreateTenantAsync(_features);
        await AddPolicyAsync(tenant);
        var orderId = await OrderFromRequisitionAsync(tenant);
        await _host.InTenantAsync(tenant, async services =>
        {
            var orders = services.GetRequiredService<IPurchaseOrderStore>();
            var order = await orders.FindByIdAsync(orderId, TestContext.Current.CancellationToken);

            order.Currency = "ZZZ";
            await orders.UpdateAsync(order, TestContext.Current.CancellationToken);
        });

        // Act
        await MarkOrderedAsync(tenant, orderId);
        var order = await FindAsync(tenant, orderId);

        // Assert
        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
    }

    private Task AddPolicyAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            policy.Name = "PurchaseOrdersOver1000";
            policy.Title = "Purchase orders over 1,000 USD";
            policy.Type = InventoryConstants.PurchaseOrderApprovalType;
            policy.MinimumAmount = 1000m;
            policy.Currency = "USD";
            policy.RequiredApprovals = 1;
            policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = "ManageInventory" }];
            await policies.CreateAsync(policy, TestContext.Current.CancellationToken);
        });

    private async Task<string> OrderFromRequisitionAsync(TestTenant tenant)
    {
        var (stockItemId, _) = await ProcurementHost.AddRouterAsync(_host, tenant);

        return await _host.InTenantAsync(tenant, async services =>
        {
            var requisitions = services.GetRequiredService<PurchaseRequisitionManager>();
            var requisition = await requisitions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            requisition.Title = "Core routers";
            requisition.Status = PurchaseRequisitionStatus.Submitted;
            requisition.Lines = [new PurchaseRequisitionLine { StockItemId = stockItemId, Quantity = 10, UnitCost = 5000m, Supplier = "Northwind Traders" }];
            await requisitions.CreateAsync(requisition, TestContext.Current.CancellationToken);

            var made = await services.GetRequiredService<IPurchaseRequisitionService>().CreatePurchaseOrdersAsync([requisition.ItemId], new StockActor(null, "Purchasing"), TestContext.Current.CancellationToken);

            Assert.True(made.Errors.Count == 0, string.Join(" ", made.Errors));

            return Assert.Single(made.PurchaseOrders).ItemId;
        });
    }

    private Task<PurchaseOrderOrderingOutcome> MarkOrderedAsync(TestTenant tenant, string orderId)
        => _host.InTenantAsync(tenant, async services => await services.GetRequiredService<PurchaseOrderOrdering>().MarkOrderedAsync(
            await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "buyer"), new Claim(ClaimTypes.Name, "buyer")], "Test")),
            TestContext.Current.CancellationToken));

    private Task<PurchaseOrder> FindAsync(TestTenant tenant, string orderId)
        => _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IPurchaseOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken));
}
