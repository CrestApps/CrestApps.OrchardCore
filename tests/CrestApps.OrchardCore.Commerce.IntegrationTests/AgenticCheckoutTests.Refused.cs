using System.Text.Json;
using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;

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
        var sku = await FindStockedItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        var orders = await ListAgentOrdersAsync();

        // Act 1: no lock can be taken while the agent opens a checkout.
        var busy = await OpenRefusedCheckoutAsync(agent, sku, isItsOwnLockBusy: true);

        // Assert 1: refused, and what was started for it is let go.
        Assert.Equal(409, busy.Status);
        Assert.Equal(held, await CountHeldUnitsAsync(sku));

        var refused = await FindRefusedOrderAsync(orders);
        Assert.Equal((OrderStatus.Canceled, OrderCancelReason.CheckoutCanceled), (refused.Status, refused.CancelReason));

        // Act 2: the agent asks again.
        var id = await CreateReadyCheckoutAsync(agent, sku);

        // Assert 2: one checkout holds the stock, once, and can be paid.
        Assert.Equal(held + 1, await CountHeldUnitsAsync(sku));

        var completed = await agent.SendAsync("checkout_sessions/" + id + "/complete", Payment("tok_test_success"));

        Assert.Equal("completed", completed.Json["status"].GetValue<string>());
        await AssertPaidOnceAsync(id);
    }

    /// <summary>
    /// The store checkout's lock is free, but the same stock changes at the moment it is let go, so what the engine did is
    /// rolled back and its scope saves nothing any more.
    /// </summary>
    [Fact]
    public async Task ANewCheckoutRefusedAsBusy_LetsGoOfItsStock_WhenTheStockChangesAtThatMoment()
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var sku = await FindStockedItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        var orders = await ListAgentOrdersAsync();

        _fixture.CanceledCheckouts.Once = async () =>
        {
            // The scope that cancels has read the item, and someone else saves it first.
            await ShellScope.Services.GetRequiredService<IStockItemStore>().FindBySkuAsync(sku, cancellationToken: TestContext.Current.CancellationToken);
            await ShellScope.UsingChildScopeAsync(async scope =>
            {
                var items = scope.ServiceProvider.GetRequiredService<IStockItemStore>();
                var item = await items.FindBySkuAsync(sku, cancellationToken: TestContext.Current.CancellationToken);
                item.OnHand++;
                await items.UpdateAsync(item, TestContext.Current.CancellationToken);
            });
        };

        // Act
        var busy = await OpenRefusedCheckoutAsync(agent, sku, isItsOwnLockBusy: false);

        // Assert
        Assert.Null(_fixture.CanceledCheckouts.Once);
        Assert.Equal(409, busy.Status);
        Assert.Equal(held, await CountHeldUnitsAsync(sku));
        Assert.Equal(OrderStatus.Canceled, (await FindRefusedOrderAsync(orders)).Status);
    }

    [Fact]
    public async Task ANewCheckoutRefusedAsBusy_IsLeftAlone_WhenAPaymentOfItWasBegun()
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var sku = await FindStockedItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        var orders = await ListAgentOrdersAsync();

        // Nobody is told the id of a checkout that is refused, so the test begins the payment. It is stored with the request,
        // which is writing at that moment: SQLite lets nobody else in.
        _fixture.Locks.WhenRefused = async () =>
        {
            var services = ShellScope.Services;
            var (_, all) = await services.GetRequiredService<IOrderStore>().PageAsync(new OrderQuery(), 0, 500, TestContext.Current.CancellationToken);
            var order = Assert.Single(all, order => order.Channel == AgenticCommerceStorage.OrderChannel && !orders.Any(earlier => earlier.ItemId == order.ItemId));

            await services.GetRequiredService<IPaymentAttemptStore>().CreateAsync(new PaymentAttempt
            {
                ItemId = IdGenerator.GenerateId(),
                SessionId = order.CheckoutSessionId,
                ProviderKey = "test",
                ObligationId = CheckoutObligations.OneTime,
                ExpectedAmount = order.Total ?? 0m,
                Currency = order.Currency,
                State = PaymentAttemptState.Pending,
            }, TestContext.Current.CancellationToken);
        };

        // Act: whoever pays has the lock of the store checkout.
        var busy = await OpenRefusedCheckoutAsync(agent, sku, isItsOwnLockBusy: true);

        // Assert: the agent is refused, and what is being paid is neither canceled nor sold to someone else.
        Assert.Null(_fixture.Locks.WhenRefused);
        Assert.Equal(409, busy.Status);

        var paying = await FindRefusedOrderAsync(orders);
        Assert.Equal((OrderStatus.AwaitingPayment, held + 1), (paying.Status, await CountHeldUnitsAsync(sku)));

        // And it is let go like any other checkout that ends.
        await _fixture.InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().CancelAsync(paying.CheckoutSessionId, "The test is done.", TestContext.Current.CancellationToken));
        Assert.Equal(held, await CountHeldUnitsAsync(sku));
    }

    [Fact]
    public async Task ANewCheckoutRefusedAsBusy_LetsGoOfItsStock_WhenItsStoreCheckoutCannotBeCanceled()
    {
        // Arrange: the allowance's lock can't be taken, and then asking for any other fails.
        using var agent = await CreatePlatformAsync();
        var sku = await FindStockedItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        var orders = await ListAgentOrdersAsync();
        var isRefused = false;

        // Act
        var busy = await OpenRefusedCheckoutAsync(agent, sku, key =>
        {
            if (isRefused && key.StartsWith(CheckoutConstants.SessionLockPrefix, StringComparison.Ordinal))
            {
                throw new IOException("The locks can't be reached.");
            }

            var isAllowance = key.StartsWith("agent-checkout-allowance:", StringComparison.Ordinal);
            isRefused |= isAllowance;

            return isAllowance;
        });

        // Assert
        Assert.True(isRefused);
        Assert.Equal("409 conflict", $"{busy.Status} {busy.Json["code"]}");
        Assert.Equal(held, await CountHeldUnitsAsync(sku));
        Assert.Equal(OrderStatus.Canceled, (await FindRefusedOrderAsync(orders)).Status);
    }

    [Fact]
    public async Task ANewCheckoutRefusedAsBusy_LetsGoOfItsStock_WhenTheAgentStoppedWaiting()
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var sku = await FindStockedItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        var orders = await ListAgentOrdersAsync();

        // Act: the agent hangs up while the store waits for the lock of its allowance, and the store notices.
        await HangUpAtTheAllowanceAsync(agent, sku, isRefused: true);

        // Assert: the store finished on its own.
        Assert.Equal(OrderStatus.Canceled, (await FindRefusedOrderAsync(orders)).Status);
        Assert.Equal(held, await CountHeldUnitsAsync(sku));
    }

    [Fact]
    public async Task ANewCheckout_IsMadeAndCounted_WhenTheAgentStoppedWaiting()
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var sku = await FindStockedItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        var orders = await ListAgentOrdersAsync();

        // Act: the agent stops waiting while the store finishes the checkout.
        await HangUpAtTheAllowanceAsync(agent, sku, isRefused: false);

        // Assert: the order that holds the stock belongs to a checkout that is counted.
        var order = await FindRefusedOrderAsync(orders);
        Assert.Equal((OrderStatus.AwaitingPayment, held + 1), (order.Status, await CountHeldUnitsAsync(sku)));

        var checkout = await _fixture.InTenantAsync(services => services.GetRequiredService<IAgentCheckoutStore>().FindByOrderIdAsync(order.ItemId, TestContext.Current.CancellationToken));
        Assert.NotNull(checkout);
        Assert.False(checkout.IsTerminal);
    }

    [Fact]
    public async Task ANewCheckoutThatCannotBeFinished_LetsGoOfItsStock()
    {
        // Arrange: asking for the lock it is counted under fails.
        using var agent = await CreatePlatformAsync();
        var sku = await FindStockedItemIdAsync();
        var held = await CountHeldUnitsAsync(sku);
        var orders = await ListAgentOrdersAsync();

        // Act: the store answers with an error, which isn't JSON.
        await Assert.ThrowsAnyAsync<JsonException>(() => OpenRefusedCheckoutAsync(agent, sku, key =>
            key.StartsWith("agent-checkout-allowance:", StringComparison.Ordinal) ? throw new IOException("The locks can't be reached.") : false));

        // Assert
        Assert.Equal(OrderStatus.Canceled, (await FindRefusedOrderAsync(orders)).Status);
        Assert.Equal(held, await CountHeldUnitsAsync(sku));
    }

    [Fact]
    public async Task ANewCheckoutRefusedAsBusy_IsStillAnsweredAsBusy_WhenItsOrderCannotBeCanceled()
    {
        // Arrange
        using var agent = await CreatePlatformAsync();
        var sku = await FindStockedItemIdAsync();
        ApiResponse busy;
        _fixture.CanceledOrders.Fails = true;

        // Act
        try
        {
            busy = await OpenRefusedCheckoutAsync(agent, sku, isItsOwnLockBusy: true);
        }
        finally
        {
            _fixture.CanceledOrders.Fails = false;
        }

        // Assert: the agent is told to try again, not that the store broke.
        Assert.Equal("409 conflict", $"{busy.Status} {busy.Json["code"]}");
    }

    // Opens a checkout and hangs up when the store asks for the lock of the platform's allowance. Returns when the store is done.
    private async Task HangUpAtTheAllowanceAsync(AgentClient agent, string sku, bool isRefused)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _fixture.Locks.Refuses = key =>
        {
            if (!key.StartsWith("agent-checkout-allowance:", StringComparison.Ordinal))
            {
                return false;
            }

            var request = ShellScope.Services.GetRequiredService<IHttpContextAccessor>().HttpContext;
            request.Response.OnCompleted(() =>
            {
                ended.TrySetResult();

                return Task.CompletedTask;
            });
            agent.Dispose();

            Assert.True(request.RequestAborted.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)));

            return isRefused;
        };

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.SendAsync("checkout_sessions", new
            {
                line_items = new[] { new { id = sku, quantity = 1 } },
                currency = "usd",
            }));
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        }
        finally
        {
            _fixture.Locks.Refuses = null;
        }
    }

    // Opens a checkout while the lock of the platform's allowance can't be taken, and perhaps no store checkout's either.
    private Task<ApiResponse> OpenRefusedCheckoutAsync(AgentClient agent, string sku, bool isItsOwnLockBusy)
        => OpenRefusedCheckoutAsync(agent, sku, key =>
            key.StartsWith("agent-checkout-allowance:", StringComparison.Ordinal) ||
            (isItsOwnLockBusy && key.StartsWith(CheckoutConstants.SessionLockPrefix, StringComparison.Ordinal)));

    private async Task<ApiResponse> OpenRefusedCheckoutAsync(AgentClient agent, string sku, Func<string, bool> refuses)
    {
        _fixture.Locks.Refuses = refuses;

        try
        {
            return await agent.SendAsync("checkout_sessions", new
            {
                line_items = new[] { new { id = sku, quantity = 1 } },
                currency = "usd",
            });
        }
        finally
        {
            _fixture.Locks.Refuses = null;
        }
    }

    // The units of an item that unpaid orders hold.
    private Task<int> CountHeldUnitsAsync(string sku)
        => _fixture.InTenantAsync(async services =>
        {
            var item = await services.GetRequiredService<IStockItemStore>().FindBySkuAsync(sku, cancellationToken: TestContext.Current.CancellationToken);

            Assert.NotNull(item);

            return item.Reserved;
        });

    private Task<Order[]> ListAgentOrdersAsync()
        => _fixture.InTenantAsync(async services =>
        {
            var (count, orders) = await services.GetRequiredService<IOrderStore>().PageAsync(new OrderQuery(), 0, 500, TestContext.Current.CancellationToken);

            Assert.InRange(count, 0, 500);

            return orders.Where(order => order.Channel == AgenticCommerceStorage.OrderChannel).ToArray();
        });

    // The one order a refused checkout had made.
    private async Task<Order> FindRefusedOrderAsync(Order[] before)
        => Assert.Single(await ListAgentOrdersAsync(), order => !before.Any(earlier => earlier.ItemId == order.ItemId));
}
