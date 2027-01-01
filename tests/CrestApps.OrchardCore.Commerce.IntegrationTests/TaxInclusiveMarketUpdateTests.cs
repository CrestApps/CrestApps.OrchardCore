using System.Net;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Markets;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store in Germany whose market says that its prices include tax. An order without a currency was in no market, so its
/// checkout added 19% on top of a price that included it already: €119 for €100. With its currency it follows the market, as
/// the buyer's own cart does.
/// </summary>
public sealed class TaxInclusiveMarketUpdateTests : IAsyncLifetime
{
    private const string ProductType = "Souvenir";

    private OrchardTestHost _host;

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(TaxInclusiveMarketUpdateTests).Assembly,
            Name = "tax-inclusive",
            RunBackgroundTasks = false,
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe,
        [
            OrderConstants.Features.Orders,
            CheckoutConstants.Features.TestProvider,
            MarketsConstants.Feature,
            TaxationConstants.Feature.Taxation,
            TransactionsConstants.Features.Area,
        ]);

        await InTenantAsync(async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.BaseUrl = _host.BaseAddress.ToString();
            site.Put(new CheckoutSettings { Currency = "EUR" });
            await siteService.UpdateSiteSettingsAsync(site);

            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ProductType, type => type
                .WithPart(nameof(ProductPart), part => part.WithSettings(new ProductPartSettings { DefaultCurrency = "EUR" })));

            var germany = new TaxJurisdiction { ItemId = IdGenerator.GenerateId(), Name = "Germany", Code = "DE", Level = JurisdictionLevel.Country, Country = "DE" };
            await services.GetRequiredService<INamedCatalogManager<TaxJurisdiction>>().CreateAsync(germany);
            await services.GetRequiredService<INamedSourceCatalogManager<TaxRule>>().CreateAsync(new TaxRule
            {
                ItemId = IdGenerator.GenerateId(),
                Name = "VAT",
                TaxName = "VAT",
                TaxCode = "VAT",
                JurisdictionId = germany.ItemId,
                Source = TaxCalculationMethodNames.Percentage,
                Rate = 0.19m,
            });
            await services.GetRequiredService<IMarketStore>().CreateAsync(new Market { ItemId = IdGenerator.GenerateId(), Name = "Germany", Countries = ["DE"], Currency = "EUR", PricesIncludeTax = true });

            return true;
        });

        // The site makes its links from its routes, which its first request builds.
        using var client = new HttpClient { BaseAddress = _host.BaseAddress };
        using var response = await client.GetAsync("Login");
    }

    public ValueTask DisposeAsync()
        => _host.DisposeAsync();

    [Fact]
    public async Task AnOpenOrder_ComesToTheSameTotalEverywhere_AndIsPaidInFull()
    {
        // Arrange: sent before the update, which then gives it its currency.
        var orderId = await StoreOrderAsync();
        await RunStepAsync();

        // Act: the buyer opens the pay link and says where they live.
        using var buyer = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() });
        var links = await InTenantAsync(async services =>
        {
            var order = await FindOrderAsync(services, orderId);
            var orderLinks = services.GetRequiredService<IOrderLinkService>();

            return (Pay: await orderLinks.CreatePayUrlAsync(order), View: await orderLinks.CreateUrlAsync(order));
        });
        using var opened = await buyer.GetAsync(links.Pay, TestContext.Current.CancellationToken);
        var (sessionId, invoice) = await EnterAddressAsync(orderId);

        // Assert 1: the checkout, the page behind the buyer's link and the page staff see say €100, and none says €119.
        using var staff = await _host.CreateClientAsync(userName: TestSiteLogin.UserName, password: TestSiteLogin.Password, cancellationToken: TestContext.Current.CancellationToken);
        var checkoutPage = await buyer.GetStringAsync(opened.RequestMessage.RequestUri, TestContext.Current.CancellationToken);
        var buyerPage = await buyer.GetStringAsync(links.View, TestContext.Current.CancellationToken);
        var staffPage = await staff.GetStringAsync($"Admin/orders/{orderId}", TestContext.Current.CancellationToken);

        Assert.Equal(("EUR", 100m, 15.97m), (invoice.Currency, invoice.GrandTotal, invoice.TaxAmount));
        Assert.Contains("EUR 100.00", checkoutPage, StringComparison.Ordinal);
        Assert.Contains("€100", WebUtility.HtmlDecode(buyerPage), StringComparison.Ordinal);
        Assert.Contains("€100", WebUtility.HtmlDecode(staffPage), StringComparison.Ordinal);

        // The amount, not the digits alone: a page's links have a port and a token, which can have them too.
        Assert.All([checkoutPage, buyerPage, staffPage], page => Assert.DoesNotMatch(@"(€|¤|EUR )119|119\.00", WebUtility.HtmlDecode(page)));

        // Act 2
        await PayAsync(sessionId);

        // Assert 2: paid in full, with nothing owed or listed as a payment that is too small.
        await InTenantAsync(async services =>
        {
            var order = await FindOrderAsync(services, orderId);
            var money = await services.GetRequiredService<OrderOperationsService>().GetMoneyAsync(order, TestContext.Current.CancellationToken);

            Assert.Equal((OrderStatus.Paid, "EUR", 100m, 15.97m), (order.Status, order.Currency, order.Total, order.TaxAmount));
            Assert.Equal((0m, 100m), (money.Outstanding, money.Refundable));
            Assert.Equal(0, (await services.GetRequiredService<IPaymentIssueStore>().PageAsync(1, 10, status: null, TestContext.Current.CancellationToken)).Count);

            return true;
        });
    }

    [Fact]
    public async Task AnOrderPaidBeforeTheUpdate_KeepsItsAmount_AndAllOfItIsRefunded()
    {
        // Arrange: a checkout from before the update, in no market, added the tax on top. The order was stored without a currency.
        var orderId = await StoreOrderAsync();
        await InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().StartAsync(new StartCheckoutRequest { ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = orderId }, TestContext.Current.CancellationToken));
        var (sessionId, invoice) = await EnterAddressAsync(orderId);
        Assert.Equal(119m, invoice.GrandTotal);
        await PayAsync(sessionId);
        await InTenantAsync(async services =>
        {
            var order = await FindOrderAsync(services, orderId);
            order.Currency = null;
            await services.GetRequiredService<IOrderStore>().UpdateAsync(order, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        await RunStepAsync();
        var updated = await InTenantAsync(services => FindOrderAsync(services, orderId));
        var refund = await InTenantAsync(async services => await services.GetRequiredService<OrderOperationsService>().RefundAsync(
            await FindOrderAsync(services, orderId), amount: null, "Changed their mind", restock: false, "admin", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((OrderStatus.Paid, "EUR", 119m, 19m), (updated.Status, updated.Currency, updated.Total, updated.TaxAmount));
        Assert.True(refund.Succeeded, string.Join(" ", refund.Errors));
        Assert.Equal(119m, refund.Refunded);

        await InTenantAsync(async services =>
        {
            var order = await FindOrderAsync(services, orderId);

            Assert.Equal(0m, (await services.GetRequiredService<OrderOperationsService>().GetMoneyAsync(order, TestContext.Current.CancellationToken)).Refundable);
            Assert.Equal(0, (await services.GetRequiredService<IPaymentIssueStore>().PageAsync(1, 10, status: null, TestContext.Current.CancellationToken)).Count);

            return true;
        });
    }

    // An order staff made and sent, as versions that kept no currency stored it.
    private Task<string> StoreOrderAsync()
        => InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var souvenir = await contentManager.NewAsync(ProductType);
            souvenir.DisplayText = "Cuckoo clock";
            souvenir.Alter<ProductPart>(part => part.Price = 100m);
            await contentManager.CreateAsync(souvenir, VersionOptions.Published);

            var order = new Order
            {
                ItemId = IdGenerator.GenerateId(),
                OrderNumber = "SENT-1",
                Status = OrderStatus.Draft,
                Channel = OrderChannels.Draft,
                CustomerEmail = "pat@example.com",
                CustomerName = "Pat",
                Invoice = new OrderInvoice { SentUtc = DateTime.UtcNow, CreatedBy = "admin" },
                Lines = [new OrderLine { LineId = "line-1", ContentItemId = souvenir.ContentItemId, ContentItemVersionId = souvenir.ContentItemVersionId, ContentType = ProductType, Title = "Cuckoo clock", Quantity = 1, UnitPrice = 100m, LineTotal = 100m }],
                Subtotal = 100m,
                CreatedUtc = DateTime.UtcNow,
                ModifiedUtc = DateTime.UtcNow,
            };

            await services.GetRequiredService<IOrderStore>().CreateAsync(order, TestContext.Current.CancellationToken);

            return order.ItemId;
        });

    private Task<bool> RunStepAsync()
        => InTenantAsync(services => services.GetServices<IResumableStep>().Single(step => step.Name == "Orders.Currency").RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

    // What the checkout does once its buyer entered an address in Germany.
    private Task<(string SessionId, CheckoutInvoice Invoice)> EnterAddressAsync(string orderId)
        => InTenantAsync(async services =>
        {
            var sessions = services.GetRequiredService<ICheckoutSessionStore>();
            var session = await sessions.GetByReferenceAsync(CheckoutReferenceTypes.Order, orderId, cancellationToken: TestContext.Current.CancellationToken);

            session.Put(new CheckoutContactInfo
            {
                DisplayName = "Pat",
                Email = "pat@example.com",
                BillingAddress = new Address { AddressLine1 = "Hauptstraße 1", City = "Berlin", PostalCode = "10115", Country = "DE" },
            });

            await services.GetRequiredService<CheckoutInvoiceBuilder>().BuildAsync(new CheckoutFlow(session));
            await sessions.SaveAsync(session, TestContext.Current.CancellationToken);

            Assert.True(session.TryGet<CheckoutInvoice>(out var invoice));

            return (session.SessionId, invoice);
        });

    private Task<bool> PayAsync(string sessionId)
        => InTenantAsync(async services =>
        {
            var engine = services.GetRequiredService<ICheckoutEngine>();
            var begun = await engine.BeginPaymentAsync(sessionId, new BeginPaymentOptions { ProviderKey = "test" }, TestContext.Current.CancellationToken);
            Assert.True(begun.Succeeded, begun.ErrorMessage);

            var completed = await engine.TryCompleteAsync(sessionId, TestContext.Current.CancellationToken);
            Assert.True(completed.IsCompleted, completed.ErrorMessage ?? completed.Status.ToString());

            return true;
        });

    private static async Task<Order> FindOrderAsync(IServiceProvider services, string orderId)
        => await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken);

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);
}
