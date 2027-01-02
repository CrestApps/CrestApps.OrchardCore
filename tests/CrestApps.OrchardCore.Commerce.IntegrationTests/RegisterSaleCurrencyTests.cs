using System.Security.Claims;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PointOfSale;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A sale that was rung up, and stored without a currency, just before the store was updated: the buyer stands at the
/// register. It's finished, unless it holds a product priced in another currency than the store's and the buyer handed nothing
/// over for it yet: then it's voided and rung up again.
/// </summary>
public sealed class RegisterSaleCurrencyTests : IAsyncLifetime
{
    private OrchardTestHost _host;

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(RegisterSaleCurrencyTests).Assembly,
            Name = "register-currency",
            RunBackgroundTasks = false,
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, [PosConstants.Feature]);
    }

    public ValueTask DisposeAsync()
        => _host.DisposeAsync();

    [Fact]
    public async Task ASale_IsFinished()
    {
        // Arrange
        var (sessionId, orderId) = await RingUpAsync();
        await RemoveCurrencyAsync(orderId, soldInEuros: false);

        // Act
        var result = await PayAsync(sessionId, cash: null, card: true);

        // Assert
        Assert.True(result.Status == PosPaymentStatus.Completed, result.Error);

        var order = await FindOrderAsync(orderId);
        Assert.Equal((OrderStatus.Paid, "USD", 20m), (order.Status, order.Currency, order.Total));
    }

    [Fact]
    public async Task ASaleWithCashTaken_IsFinishedByCard_AndGetsTheCurrencyItWasPaidIn()
    {
        // Arrange: 20.00 rung up, 5.00 of it handed over in cash.
        var (sessionId, orderId) = await RingUpAsync();
        Assert.Equal(PosPaymentStatus.Due, (await PayAsync(sessionId, cash: 5m, card: false)).Status);
        await RemoveCurrencyAsync(orderId, soldInEuros: true);

        // Act
        var result = await PayAsync(sessionId, cash: null, card: true);

        // Assert
        Assert.True(result.Status == PosPaymentStatus.Completed, result.Error);

        var order = await FindOrderAsync(orderId);
        Assert.Equal((OrderStatus.Paid, "USD", 20m), (order.Status, order.Currency, order.Total));
        Assert.Equal(5m, Assert.Single(order.Tenders).Amount);
    }

    [Fact]
    public async Task ASaleWithAllCashTaken_IsFinished()
    {
        // Arrange
        var (sessionId, orderId) = await RingUpAsync();
        await RemoveCurrencyAsync(orderId, soldInEuros: true);

        // Act
        var result = await PayAsync(sessionId, cash: 50m, card: false);

        // Assert
        Assert.True(result.Status == PosPaymentStatus.Completed, result.Error);
        Assert.Equal(30m, result.Change);

        var order = await FindOrderAsync(orderId);
        Assert.Equal((OrderStatus.Paid, "USD"), (order.Status, order.Currency));
    }

    [Fact]
    public async Task ASaleWithNothingTaken_IsRefused_AndCanBeVoided()
    {
        // Arrange
        var (sessionId, orderId) = await RingUpAsync();
        await RemoveCurrencyAsync(orderId, soldInEuros: true);

        // Act
        var result = await PayAsync(sessionId, cash: null, card: true);
        var voided = await InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().CancelAsync(sessionId, "Voided at the register", TestContext.Current.CancellationToken));

        // Assert: no card was charged, and the order is canceled.
        Assert.Equal((PosPaymentStatus.Failed, "The currency of this sale isn't known. Void it and ring it up again."), (result.Status, result.Error));
        Assert.Equal(CheckoutCompletionStatus.Canceled, voided.Status);
        Assert.Equal(OrderStatus.Canceled, (await FindOrderAsync(orderId)).Status);
        Assert.DoesNotContain(
            await InTenantAsync(services => services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(sessionId, TestContext.Current.CancellationToken)),
            attempt => attempt.State == PaymentAttemptState.Succeeded);
    }

    private async Task<(string SessionId, string OrderId)> RingUpAsync()
    {
        var staff = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1"), new Claim(ClaimTypes.Name, "Sam")], "test"));
        var register = new Register { ItemId = IdGenerator.GenerateId(), Name = "Front counter", Currency = "USD" };
        var department = new PosDepartment { ItemId = IdGenerator.GenerateId(), Name = "Gifts " + IdGenerator.GenerateId() };

        return await InTenantAsync(async services =>
        {
            await services.GetRequiredService<IRegisterStore>().CreateAsync(register, TestContext.Current.CancellationToken);
            await services.GetRequiredService<IPosDepartmentStore>().CreateAsync(department, TestContext.Current.CancellationToken);

            var shift = await services.GetRequiredService<PosShiftService>().OpenAsync(register, openingFloat: 100m, staff, TestContext.Current.CancellationToken);
            var sale = await services.GetRequiredService<PosSaleService>().StartAsync(register, shift, [new PosSaleLine { DepartmentId = department.ItemId, Amount = 20m }], buyer: null, staff, TestContext.Current.CancellationToken);

            Assert.True(sale.Succeeded, string.Join(" ", sale.Problems));

            return (sale.Session.SessionId, sale.Order.ItemId);
        });
    }

    private Task<PosPaymentResult> PayAsync(string sessionId, decimal? cash, bool card)
        => InTenantAsync(async services => await services.GetRequiredService<PosSaleService>().PayAsync(
            await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(sessionId, TestContext.Current.CancellationToken),
            cash,
            card,
            approvalCode: null,
            readerId: null,
            TestContext.Current.CancellationToken));

    // Stores the order the way versions that kept no currency did.
    private Task RemoveCurrencyAsync(string orderId, bool soldInEuros)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var orders = services.GetRequiredService<IOrderStore>();
            var order = await orders.FindByIdAsync(orderId, TestContext.Current.CancellationToken);

            order.Currency = null;

            if (soldInEuros)
            {
                var contentManager = services.GetRequiredService<IContentManager>();
                var product = await contentManager.NewAsync("ImportedGift");
                product.Alter<ProductPart>(part => part.Currency = "EUR");
                await contentManager.CreateAsync(product, VersionOptions.Published);

                order.Lines[0].ContentItemId = product.ContentItemId;
            }

            await orders.UpdateAsync(order, TestContext.Current.CancellationToken);
        });

    private Task<Order> FindOrderAsync(string orderId)
        => InTenantAsync(async services => await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken));

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);
}
