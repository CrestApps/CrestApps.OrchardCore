using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// What a new checkout that is refused leaves behind.
/// </summary>
public sealed partial class AgenticCheckoutTests
{
    /// <summary>
    /// Issue 1798: a new checkout is ordered and its stock held before it is counted against the platform's allowance. When
    /// the allowance is busy because no lock can be taken at that moment, the store checkout's own lock can't be taken
    /// either, and the stock stayed held for a checkout nobody knew.
    /// </summary>
    [Fact]
    public async Task ANewCheckoutRefusedAsBusy_LetsGoOfItsStock_WhenItsOwnLockIsBusyToo()
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var sku = await FindItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        ApiResponse busy;

        // Act 1: no lock can be taken while the agent opens a checkout.
        _fixture.Locks.Refuses = key =>
            key.StartsWith("agent-checkout-allowance:", StringComparison.Ordinal) ||
            key.StartsWith(CheckoutConstants.SessionLockPrefix, StringComparison.Ordinal);

        try
        {
            busy = await agent.SendAsync("checkout_sessions", new
            {
                line_items = new[] { new { id = sku, quantity = 1 } },
                currency = "usd",
            });
        }
        finally
        {
            _fixture.Locks.Refuses = null;
        }

        // Assert 1: refused, and what was started for it is let go.
        Assert.Equal(409, busy.Status);
        Assert.Equal(held, await CountHeldUnitsAsync(sku));

        var refused = await FindNewestAgentOrderAsync();
        Assert.Equal((OrderStatus.Canceled, OrderCancelReason.CheckoutCanceled), (refused.Status, refused.CancelReason));

        // Act 2: the agent asks again.
        var id = await CreateReadyCheckoutAsync(agent);

        // Assert 2: one checkout holds the stock, once, and can be paid.
        Assert.Equal(held + 1, await CountHeldUnitsAsync(sku));

        var completed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.Equal("completed", completed.Json["status"].GetValue<string>());
        await AssertPaidOnceAsync(id);
    }

    // The units of an item that unpaid orders hold.
    private Task<int> CountHeldUnitsAsync(string sku)
        => _fixture.InTenantAsync(async services =>
        {
            var item = await services.GetRequiredService<IStockItemStore>().FindBySkuAsync(sku, cancellationToken: TestContext.Current.CancellationToken);

            Assert.NotNull(item);

            return item.Reserved;
        });

    private Task<Order> FindNewestAgentOrderAsync()
        => _fixture.InTenantAsync(async services =>
        {
            var (_, orders) = await services.GetRequiredService<IOrderStore>().PageAsync(new OrderQuery(), 0, 50, TestContext.Current.CancellationToken);

            return orders.Where(order => order.Channel == AgenticCommerceStorage.OrderChannel).MaxBy(order => order.CreatedUtc);
        });
}
