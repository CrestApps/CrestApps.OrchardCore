using System.Collections.Concurrent;
using System.Net;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Staff change a draft while the buyer still has a page of it open, in the same currency or in another. That page is closed first,
/// and the buyer pays the order as it is now.
/// </summary>
public sealed class DraftCurrencyMoveTests : IAsyncLifetime
{
    private const string ProductType = "Souvenir";

    private OrchardTestHost _host;

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(DraftCurrencyMoveTests).Assembly,
            Name = "draft-move",
            RunBackgroundTasks = false,
            ConfigureOrchard = builder => builder.ConfigureServices(services => services.AddScoped<ICheckoutHandler, HeldElsewhere>()),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, [OrderConstants.Features.Orders, CheckoutConstants.Features.TestProvider]);

        await InTenantAsync(async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.BaseUrl = _host.BaseAddress.ToString();
            await siteService.UpdateSiteSettingsAsync(site);

            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ProductType, type => type.WithPart(nameof(ProductPart)));

            return true;
        });

        // The site makes its links from its routes, which its first request builds.
        using var client = new HttpClient { BaseAddress = _host.BaseAddress };
        using var response = await client.GetAsync("Login");
    }

    public ValueTask DisposeAsync()
        => _host.DisposeAsync();

    [Theory]
    [InlineData("JPY", 15000)]
    [InlineData("USD", 120)]
    public async Task ADraftThatStaffChange_ClosesThePageItsBuyerHadOpen(string currency, int price)
    {
        // Arrange
        var (orderId, page) = await CreateDraftWithAnOpenPageAsync();

        // Act: staff swap the product for another.
        var (_, problems) = await SaveDraftAsync(orderId, await CreateProductAsync(currency, price), currency);

        // Assert: nothing can be paid on the old page, and the pay link bills the order as it is now.
        Assert.Empty(problems);
        Assert.False(await BeginPaymentAsync(page));
        Assert.Equal((OrderStatus.Draft, currency, price), await ReadOrderAsync(orderId));

        var now = await OpenPayLinkAsync(orderId);
        var invoice = await InTenantAsync(async services => (await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(now)).TryGet<CheckoutInvoice>(out var built) ? built : null);

        Assert.Equal((currency, price), (invoice.Currency, invoice.GrandTotal));
    }

    /// <summary>
    /// A payment begun on that page may still go through, so the order stays as it is.
    /// </summary>
    [Theory]
    [InlineData("JPY", 15000)]
    [InlineData("USD", 120)]
    public async Task ADraftWhosePaymentMayStillGoThrough_StaysAsItsBuyerPaysIt(string currency, int price)
    {
        // Arrange
        var (orderId, page) = await CreateDraftWithAnOpenPageAsync();

        Assert.True(await BeginPaymentAsync(page));

        // Act: staff swap the product for another, and the payment goes through afterwards.
        var (saved, problems) = await SaveDraftAsync(orderId, await CreateProductAsync(currency, price), currency);
        var completed = await InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().TryCompleteAsync(page));

        // Assert
        Assert.Null(saved);
        Assert.Contains("so it can't be changed now", Assert.Single(problems), StringComparison.Ordinal);
        Assert.True(completed.IsCompleted, completed.ErrorMessage);
        Assert.Equal((OrderStatus.Paid, "USD", 100m), await ReadOrderAsync(orderId));
    }

    /// <summary>
    /// A page that staff's save closed stays closed for every request, whichever copy of it the request has.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APageThatStaffsSaveClosed_StaysClosed(bool begins)
    {
        // Arrange
        var (orderId, page) = await CreateDraftWithAnOpenPageAsync();
        var productId = await CreateProductAsync("USD", 120m);

        // Act
        var isTaken = await InTenantAsync(async services =>
        {
            Assert.NotNull(await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(page, TestContext.Current.CancellationToken));

            Assert.Empty((await SaveDraftAsync(orderId, productId, "USD")).Problems);

            var engine = services.GetRequiredService<ICheckoutEngine>();

            return begins
                ? (await engine.BeginPaymentAsync(page, new BeginPaymentOptions { ProviderKey = "test" }, TestContext.Current.CancellationToken)).Succeeded
                : (await engine.TryCompleteAsync(page, TestContext.Current.CancellationToken)).Status != CheckoutCompletionStatus.Canceled;
        });

        // Assert
        var status = await InTenantAsync(async services => (await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(page, TestContext.Current.CancellationToken)).Status);

        Assert.Equal((false, CheckoutSessionStatus.Canceled), (isTaken, status));
        Assert.Equal((OrderStatus.Draft, "USD", 120m), await ReadOrderAsync(orderId));
    }

    /// <summary>
    /// Somebody else changes what the page held at the moment it's let go. That is left to the background tasks, and the draft is
    /// saved.
    /// </summary>
    [Fact]
    public async Task ADraftIsSaved_WhenWhatItsPageHeldChangesAtThatMoment()
    {
        // Arrange
        var (orderId, page) = await CreateDraftWithAnOpenPageAsync();
        var (heldId, _) = await SaveDraftAsync(orderId: null, await CreateProductAsync("USD", 5m), "USD");
        HeldElsewhere.Holds[page] = heldId;

        // Act
        var (_, problems) = await SaveDraftAsync(orderId, await CreateProductAsync("USD", 120m), "USD");

        // Assert
        Assert.Empty(problems);
        Assert.Empty(HeldElsewhere.Holds);
        Assert.Equal((OrderStatus.Draft, "USD", 120m), await ReadOrderAsync(orderId));
    }

    /// <summary>
    /// A colleague saves the same draft while its page is closed. Whoever saves last is told to try again.
    /// </summary>
    [Fact]
    public async Task ADraftThatChangesWhileItsPageIsClosed_IsNotOverwritten()
    {
        // Arrange
        var (orderId, page) = await CreateDraftWithAnOpenPageAsync();
        var productId = await CreateProductAsync("USD", 120m);
        HeldElsewhere.Holds[page] = orderId;

        // Act and assert
        await Assert.ThrowsAsync<ConcurrencyException>(() => SaveDraftAsync(orderId, productId, "USD"));

        var name = await InTenantAsync(async services => (await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken)).CustomerName);

        Assert.Equal("Somebody else", name);
        Assert.Equal((OrderStatus.Draft, "USD", 100m), await ReadOrderAsync(orderId));
    }

    /// <summary>
    /// A checkout from before the update bills the store's currency, while its order gets that of its products. The pay link opens
    /// a new one and closes the old one, on whichever device it was opened.
    /// </summary>
    [Fact]
    public async Task APageFromBeforeTheUpdate_IsClosed_WhenThePayLinkOpensANewOne()
    {
        // Arrange: as versions that kept no currency stored them.
        var (orderId, _) = await SaveDraftAsync(orderId: null, await CreateProductAsync("JPY", 15000m), "JPY");
        var page = await OpenPayLinkAsync(orderId);

        await InTenantAsync(async services =>
        {
            var orders = services.GetRequiredService<IOrderStore>();
            var checkouts = services.GetRequiredService<ICheckoutSessionStore>();
            var order = await orders.FindByIdAsync(orderId, TestContext.Current.CancellationToken);
            var checkout = await checkouts.GetAsync(page, TestContext.Current.CancellationToken);

            Assert.True(checkout.TryGet<CheckoutInvoice>(out var invoice));
            invoice.Currency = "USD";
            checkout.Put(invoice);
            checkout.Currency = order.Currency = null;

            // An order's time is stored to the second, so one made in the same second as its product could be from before it.
            order.CreatedUtc = order.CreatedUtc.AddMinutes(1);

            await orders.UpdateAsync(order, TestContext.Current.CancellationToken);
            await checkouts.SaveAsync(checkout, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var now = await OpenPayLinkAsync(orderId);

        // Assert
        var (old, current) = await InTenantAsync(async services =>
        {
            var checkouts = services.GetRequiredService<ICheckoutSessionStore>();

            return (await checkouts.GetAsync(page, TestContext.Current.CancellationToken), await checkouts.GetAsync(now, TestContext.Current.CancellationToken));
        });

        Assert.NotEqual(page, now);
        Assert.Equal((CheckoutSessionStatus.Canceled, CheckoutSessionStatus.Pending), (old.Status, current.Status));
        Assert.True(current.TryGet<CheckoutInvoice>(out var billed));
        Assert.Equal(("JPY", 15000m), (billed.Currency, billed.GrandTotal));
        Assert.Equal((OrderStatus.AwaitingPayment, "JPY", 15000m), await ReadOrderAsync(orderId));
    }

    // A draft whose buyer opened the pay link on two devices and gave up on the second, so staff can change it while the first
    // page is still open.
    private async Task<(string OrderId, string Page)> CreateDraftWithAnOpenPageAsync()
    {
        var (orderId, problems) = await SaveDraftAsync(orderId: null, await CreateProductAsync("USD", 100m), "USD");

        Assert.Empty(problems);

        var first = await OpenPayLinkAsync(orderId);
        var second = await OpenPayLinkAsync(orderId);

        Assert.NotEqual(first, second);

        await InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().CancelAsync(second, "The buyer gave up."));

        Assert.Equal((OrderStatus.Draft, "USD", 100m), await ReadOrderAsync(orderId));

        return (orderId, first);
    }

    private Task<bool> BeginPaymentAsync(string page)
        => InTenantAsync(async services => (await services.GetRequiredService<ICheckoutEngine>().BeginPaymentAsync(page, new BeginPaymentOptions { ProviderKey = "test" })).Succeeded);

    // What the order's editor does when staff save it.
    private Task<(string OrderId, IReadOnlyList<string> Problems)> SaveDraftAsync(string orderId, string productId, string shownCurrency)
        => InTenantAsync(async services =>
        {
            var order = orderId is null ? null : await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId);
            var (saved, problems) = await services.GetRequiredService<DraftOrderService>().SaveAsync(
                order,
                new DraftOrderInput { CustomerEmail = "pat@example.com", ShownCurrency = shownCurrency, Lines = [new DraftOrderLineInput(LineId: null, productId, VariantId: null, Quantity: 1)] },
                "admin",
                TestContext.Current.CancellationToken);

            if (problems.Count == 0)
            {
                await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            return (saved?.ItemId, problems);
        });

    private Task<string> CreateProductAsync(string currency, decimal price)
        => InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var product = await contentManager.NewAsync(ProductType);
            product.DisplayText = "Souvenir in " + currency;
            product.Alter<ProductPart>(part => (part.Price, part.Currency) = (price, currency));
            await contentManager.CreateAsync(product, VersionOptions.Published);

            return product.ContentItemId;
        });

    // Opens the pay link in a browser of its own, and returns the checkout it leads to.
    private async Task<string> OpenPayLinkAsync(string orderId)
    {
        var url = await InTenantAsync(async services => await services.GetRequiredService<IOrderLinkService>().CreatePayUrlAsync(
            await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken)));

        using var buyer = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() });
        using var response = await buyer.GetAsync(url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await InTenantAsync(async services => (await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken)).CheckoutSessionId);
    }

    private Task<(OrderStatus Status, string Currency, decimal Subtotal)> ReadOrderAsync(string orderId)
        => InTenantAsync(async services =>
        {
            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken);

            return (order.Status, order.Currency, order.Subtotal);
        });

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Lets go of what a page held, here a second order, while somebody else changes it.
    /// </summary>
    private sealed class HeldElsewhere : CheckoutHandlerBase
    {
        private readonly IStore _store;
        private readonly IOrderStore _orders;

        public HeldElsewhere(IStore store, IOrderStore orders)
        {
            _store = store;
            _orders = orders;
        }

        // The order each checkout holds, by the checkout's id.
        public static ConcurrentDictionary<string, string> Holds { get; } = new(StringComparer.Ordinal);

        public override async Task CanceledAsync(CheckoutFlowCanceledContext context)
        {
            if (!Holds.TryRemove(context.Flow.Session.SessionId, out var heldId))
            {
                return;
            }

            var held = await _orders.FindByIdAsync(heldId);

            await using var other = _store.CreateSession();
            var theirs = new OrderStore(other);
            var changed = await theirs.FindByIdAsync(heldId);
            changed.CustomerName = "Somebody else";
            await theirs.UpdateAsync(changed);
            await other.SaveChangesAsync();

            held.CustomerName = "Let go";
            await _orders.UpdateAsync(held);
        }
    }
}
