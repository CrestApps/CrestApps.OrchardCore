using System.Net;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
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
/// The ordinary store sells in one currency, its products leave theirs blank, and they are changed or deleted now and then. Its
/// orders were stored without a currency and billed in the store's. After the update every pay link it sent still works, for the
/// same amount, and nobody has to check anything.
/// </summary>
public sealed class OneCurrencyStoreUpdateTests : IAsyncLifetime
{
    private const string ProductType = "Souvenir";

    private OrchardTestHost _host;

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(OneCurrencyStoreUpdateTests).Assembly,
            Name = "one-currency",
            RunBackgroundTasks = false,
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, [OrderConstants.Features.Orders, CheckoutConstants.Features.TestProvider]);

        await InTenantAsync(async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.BaseUrl = _host.BaseAddress.ToString();
            await siteService.UpdateSiteSettingsAsync(site);

            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ProductType, type => type
                .WithPart(nameof(ProductPart), part => part.WithSettings(new ProductPartSettings { DefaultCurrency = "USD" })));

            return true;
        });

        // The site makes its links from its routes, which its first request builds.
        using var client = new HttpClient { BaseAddress = _host.BaseAddress };
        using var response = await client.GetAsync("Login");
    }

    public ValueTask DisposeAsync()
        => _host.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryPayLinkTheStoreSent_StillWorks_AndNothingIsListed(bool afterTheStep)
    {
        // Arrange: a buyer may come before the update reached their order, or after.
        string[] orderIds = [await StoreOrderAsync("unchanged"), await StoreOrderAsync("changed"), await StoreOrderAsync("deleted")];

        if (afterTheStep)
        {
            await InTenantAsync(services => services.GetServices<IResumableStep>().Single(step => step.Name == "Orders.Currency").RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

            Assert.Equal(["USD", "USD", "USD"], await InTenantAsync(async services => (await services.GetRequiredService<IOrderStore>().GetAsync(orderIds, TestContext.Current.CancellationToken)).Select(order => order.Currency).ToArray()));
        }

        foreach (var orderId in orderIds)
        {
            // Act
            var status = await OpenPayLinkAsync(orderId);

            // Assert: the checkout bills what it did before the update.
            var (order, invoice) = await InTenantAsync(async services =>
            {
                var checkout = await services.GetRequiredService<ICheckoutSessionStore>().GetByReferenceAsync(CheckoutReferenceTypes.Order, orderId, cancellationToken: TestContext.Current.CancellationToken);

                Assert.NotNull(checkout);

                return (await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken), checkout.TryGet<CheckoutInvoice>(out var built) ? built : null);
            });

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal((OrderStatus.AwaitingPayment, "USD", 20m), (order.Status, order.Currency, order.Subtotal));
            Assert.Equal(("USD", 20m), (invoice.Currency, invoice.GrandTotal));
        }

        Assert.Equal(0, (await InTenantAsync(services => services.GetRequiredService<IPaymentIssueStore>().PageAsync(1, 10, status: null, TestContext.Current.CancellationToken))).Count);
    }

    // An order staff made and sent, as versions that kept no currency stored it.
    private Task<string> StoreOrderAsync(string product)
        => InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var souvenir = await contentManager.NewAsync(ProductType);
            souvenir.DisplayText = "Trail map";
            souvenir.Alter<ProductPart>(part => part.Price = 20m);
            await contentManager.CreateAsync(souvenir, VersionOptions.Published);

            var order = new Order
            {
                ItemId = IdGenerator.GenerateId(),
                OrderNumber = product,
                Status = OrderStatus.Draft,
                Channel = OrderChannels.Draft,
                CustomerEmail = "pat@example.com",
                CustomerName = "Pat",
                Invoice = new OrderInvoice { SentUtc = DateTime.UtcNow, CreatedBy = "admin" },
                Lines = [new OrderLine { LineId = "line-1", ContentItemId = souvenir.ContentItemId, ContentItemVersionId = souvenir.ContentItemVersionId, ContentType = ProductType, Title = "Trail map", Quantity = 1, UnitPrice = 20m, LineTotal = 20m }],
                Subtotal = 20m,
                CreatedUtc = DateTime.UtcNow,
                ModifiedUtc = DateTime.UtcNow,
            };

            await services.GetRequiredService<IOrderStore>().CreateAsync(order, TestContext.Current.CancellationToken);

            if (product == "changed")
            {
                var changed = await contentManager.GetAsync(souvenir.ContentItemId, VersionOptions.DraftRequired);
                changed.Alter<ProductPart>(part => part.Price = 25m);
                await contentManager.PublishAsync(changed);
            }
            else if (product == "deleted")
            {
                await contentManager.RemoveAsync(souvenir);
            }

            return order.ItemId;
        });

    private async Task<HttpStatusCode> OpenPayLinkAsync(string orderId)
    {
        var url = await InTenantAsync(async services => await services.GetRequiredService<IOrderLinkService>().CreatePayUrlAsync(
            await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken)));

        using var buyer = new HttpClient();
        using var response = await buyer.GetAsync(url, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);
}
