using CrestApps.Core;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// An accepted quote's product section becomes an order on a real tenant: one draft order for the quote's
/// account, its lines at the accepted prices less the discounts, in the quote's currency, made through Orders so the
/// inventory integration holds the stock. Converting the section again makes nothing more, and a section with
/// recurring or free-text lines is refused with a message that says why.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class QuoteToOrderTests
{
    private const string ProductType = "QuoteProduct";

    private readonly ProfessionalServicesTestHost _host;

    public QuoteToOrderTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task AcceptedQuote_ProductSection_BecomesOneOrder_HoldingStock()
    {
        // Arrange: two counted products (10 routers and 50 cables on hand), and an accepted quote for acc-msp with a
        // hardware section (2 routers at 249.00 less 10%, 3 cables at 12.50), a recurring section and a section of
        // free-text work.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, OrderConstants.Features.Orders, InventoryConstants.Features.Inventory);
        var (routerId, cableId, stockItemId) = await AddProductsAsync(tenant);
        var estimateId = await AcceptedQuoteAsync(tenant, routerId, cableId);

        // Act
        var converted = await ConvertAsync(tenant, estimateId, "hardware");
        var again = await ConvertAsync(tenant, estimateId, "hardware");
        var recurring = await ConvertAsync(tenant, estimateId, "monitoring");
        var freeText = await ConvertAsync(tenant, estimateId, "work");

        // Assert: one order, linked both ways.
        Assert.True(converted.Succeeded, string.Join(" ", converted.Errors));
        Assert.True(converted.Conversion.Status == EstimateConversionStatus.Done, converted.Conversion.Error);
        Assert.True(again.AlreadyDone);
        Assert.True(RecordRef.TryParse(converted.Conversion.TargetRef, out var made));
        Assert.Equal(OrderConstants.RecordKind, made.Kind);

        var order = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IOrderStore>().FindByIdAsync(made.Id, TestContext.Current.CancellationToken));
        Assert.Equal((OrderStatus.Draft, OrderChannels.Draft, "USD", "acc-msp", "buyer@fabrikam.example"), (order.Status, order.Channel, order.Currency, order.AccountId, order.CustomerEmail));
        Assert.Equal(new RecordRef(InvoicingConstants.EstimateReferenceType, estimateId), order.Source);
        Assert.Equal("PO-7731", order.PurchaseOrderNumber);
        Assert.NotNull(order.Invoice);

        var router = Assert.Single(order.Lines, line => line.ContentItemId == routerId);
        var cable = Assert.Single(order.Lines, line => line.ContentItemId == cableId);
        Assert.Equal((2, 224.10m, 224.10m, 448.20m), (router.Quantity, router.UnitPrice, router.QuotedUnitPrice, router.LineTotal));
        Assert.Equal((3, 12.50m, 37.50m), (cable.Quantity, cable.UnitPrice, cable.LineTotal));
        Assert.Equal(485.70m, order.Subtotal);

        // Orders' own events ran: the inventory integration holds the two routers for the order.
        var stock = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IStockItemStore>().FindByIdAsync(stockItemId, TestContext.Current.CancellationToken));
        Assert.Equal((10, 2), (stock.OnHand, stock.Reserved));

        // The other sections are refused, saying why.
        Assert.Equal(EstimateConversionStatus.Failed, recurring.Conversion.Status);
        Assert.Contains("recurring", recurring.Conversion.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(EstimateConversionStatus.Failed, freeText.Conversion.Status);
        Assert.Contains("Onsite setup", freeText.Conversion.Error, StringComparison.Ordinal);

        var (count, _) = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IOrderStore>().PageAsync(new OrderQuery(), 0, 50, TestContext.Current.CancellationToken));
        Assert.Equal(1, count);
    }

    private Task<EstimateCommandResult> ConvertAsync(TestTenant tenant, string estimateId, string sectionId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, sectionId, OrderConstants.RecordKind, TestContext.Current.CancellationToken));

    private async Task<(string RouterId, string CableId, string StockItemId)> AddProductsAsync(TestTenant tenant)
    {
        var (routerId, cableId) = await _host.InTenantAsync(tenant, async services =>
        {
            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ProductType, type => type
                .Creatable()
                .Listable()
                .WithPart(nameof(ProductPart))
                .WithPart(InventoryConstants.Parts.InventoryPart));

            var router = await CreateProductAsync(services, "Router", "RTR-100", 249m);
            var cable = await CreateProductAsync(services, "Cable", "CBL-5", 12.50m);

            return (router, cable);
        });

        // The products' type counts stock, so Inventory made their stock items once the products were saved: 10
        // routers and 50 cables are counted in.
        var stockItemId = await CountAsync(tenant, routerId, 10);
        await CountAsync(tenant, cableId, 50);

        return (routerId, cableId, stockItemId);
    }

    private Task<string> CountAsync(TestTenant tenant, string productId, int onHand)
        => _host.InTenantAsync(tenant, async services =>
        {
            var item = await services.GetRequiredService<IStockItemStore>().FindAsync(productId, null, cancellationToken: TestContext.Current.CancellationToken);

            Assert.NotNull(item);

            var counted = await services.GetRequiredService<IInventoryService>().SetCountAsync(item.ItemId, onHand, "Counted", new StockActor(null, "Stock room"), TestContext.Current.CancellationToken);

            Assert.True(counted.Succeeded, counted.Error.ToString());

            return item.ItemId;
        });

    private static async Task<string> CreateProductAsync(IServiceProvider services, string title, string sku, decimal price)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var product = await contentManager.NewAsync(ProductType);

        product.DisplayText = title;
        product.Alter<ProductPart>(part =>
        {
            part.Price = price;
            part.Currency = "USD";
            part.Sku = sku;
        });

        await contentManager.CreateAsync(product, VersionOptions.Published);

        return product.ContentItemId;
    }

    /// <summary>
    /// Creates, sends and accepts a quote for the account <c>acc-msp</c>: a hardware section of products, a monitoring
    /// section billed each month and a section of free-text work.
    /// </summary>
    private async Task<string> AcceptedQuoteAsync(TestTenant tenant, string routerId, string cableId)
    {
        var estimateId = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            estimate.Currency = "USD";
            estimate.PurchaseOrderNumber = "PO-7731";
            estimate.BillTo = new DocumentParty
            {
                Party = new PartyRef(PartyKinds.Account, "acc-msp"),
                Contact = new() { Name = "Fabrikam Ltd.", Email = "buyer@fabrikam.example" },
            };
            estimate.Lines =
            [
                new DocumentLine { Id = "hardware", Kind = DocumentLineKind.Section, Name = "Hardware", Quantity = 0m },
                new DocumentLine { Id = "router", Kind = DocumentLineKind.Item, ProductId = routerId, Sku = "RTR-100", Name = "Router", Quantity = 2m, UnitPrice = 249m, DiscountPercent = 10m },
                new DocumentLine { Id = "cable", Kind = DocumentLineKind.Item, ProductId = cableId, Sku = "CBL-5", Name = "Cable", Quantity = 3m, UnitPrice = 12.50m },
                new DocumentLine { Id = "monitoring", Kind = DocumentLineKind.Section, Name = "Monitoring", Quantity = 0m },
                new DocumentLine
                {
                    Id = "watch",
                    Kind = DocumentLineKind.Recurring,
                    Name = "Network monitoring",
                    Quantity = 1m,
                    UnitPrice = 99m,
                    EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month } },
                },
                new DocumentLine { Id = "work", Kind = DocumentLineKind.Section, Name = "Work", Quantity = 0m },
                new DocumentLine { Id = "setup", Kind = DocumentLineKind.Service, Name = "Onsite setup", Quantity = 1m, UnitPrice = 300m },
            ];

            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });

        var sent = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(estimateId, TestContext.Current.CancellationToken));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        var accepted = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimateId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow),
        }, TestContext.Current.CancellationToken));
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        return estimateId;
    }
}
