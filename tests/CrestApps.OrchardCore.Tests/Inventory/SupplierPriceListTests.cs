using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Suppliers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Supplier price lists (plan M16 (6)): the price that applies for a quantity, a day and a currency; purchase orders made
/// from requisitions take the suppliers' prices and lead times, a line without a supplier takes the cheapest; a
/// purchase order's lines follow the price list as they are added and their quantities change, but keep a cost the
/// buyer typed; the rules shared by the editor and the recipe step; and the recipe step itself.
/// </summary>
public sealed class SupplierPriceListTests : IAsyncLifetime
{
    // Monday 16 November 2026 in the site's time zone.
    private static readonly DateOnly _today = new(2026, 11, 16);

    private readonly Mock<ISupplierDirectory> _suppliers = new();
    private ProcurementTestStore _store;

    public SupplierPriceListTests()
    {
        _suppliers.Setup(directory => directory.FindAsync("acc-northwind", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SupplierInfo("acc-northwind", "Northwind Traders", "NW", null, 5, "USD"));
        _suppliers.Setup(directory => directory.FindAsync("acc-contoso", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SupplierInfo("acc-contoso", "Contoso Supply", "CS", null, 10, "USD"));
        _suppliers.Setup(directory => directory.FindAsync("acc-fabrikam", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SupplierInfo("acc-fabrikam", "Fabrikam Parts", "FP", null, 2, "EUR"));
    }

    public async ValueTask InitializeAsync()
        => _store = await ProcurementTestStore.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Theory]
    [InlineData(1, 10)]
    [InlineData(9, 10)]
    [InlineData(10, 9)]
    [InlineData(49, 9)]
    [InlineData(50, 8)]
    [InlineData(0, 10)]
    public void Find_QuantityBreaks_TakeTheHighestStartNotAboveTheQuantity(int quantity, decimal expected)
    {
        // Arrange
        var list = List("USD", Price("product-fw", 1, 10m), Price("product-fw", 10, 9m), Price("product-fw", 50, 8m));

        // Act
        var price = SupplierPricing.Find(list, "product-fw", null, quantity, "USD", _today);

        // Assert
        Assert.Equal(expected, price?.UnitCost);
    }

    [Theory]
    [InlineData("2026-10-15", 12)]
    [InlineData("2026-10-31", 12)]
    [InlineData("2026-11-01", 11)]
    [InlineData("2026-12-31", 11)]
    [InlineData("2027-01-01", null)]
    public void Find_Dates_OnlyThePricesValidThatDay(string day, int? expected)
    {
        // Arrange: last year's price until 31 October, the new one from 1 November until the end of the year.
        var list = List(
            "USD",
            Price("product-fw", 1, 12m, validTo: new DateOnly(2026, 10, 31)),
            Price("product-fw", 1, 11m, validFrom: new DateOnly(2026, 11, 1), validTo: new DateOnly(2026, 12, 31)));

        // Act
        var price = SupplierPricing.Find(list, "product-fw", null, 1, "USD", DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture));

        // Assert
        Assert.Equal(expected, (int?)price?.UnitCost);
    }

    [Fact]
    public void Find_Currency_OnlyInTheListsCurrency()
    {
        // Arrange
        var list = List("EUR", Price("product-fw", 1, 10m));

        // Act
        var usd = SupplierPricing.Find(list, "product-fw", null, 1, "USD", _today);
        var eur = SupplierPricing.Find(list, "product-fw", null, 1, "eur", _today);
        var unset = SupplierPricing.Find(list, "product-fw", null, 1, null, _today);

        // Assert: costs are never converted.
        Assert.Null(usd);
        Assert.Equal(10m, eur?.UnitCost);
        Assert.Equal(10m, unset?.UnitCost);
    }

    [Fact]
    public void Find_NoMatch_GivesNoPrice()
    {
        // Arrange: a break that starts at ten units, an expired price, and another product.
        var list = List(
            "USD",
            Price("product-fw", 10, 9m),
            Price("product-sw", 1, 5m, validTo: new DateOnly(2026, 1, 31)),
            Price("product-ap", 1, 7m));

        // Act
        var belowTheBreak = SupplierPricing.Find(list, "product-fw", null, 5, "USD", _today);
        var expired = SupplierPricing.Find(list, "product-sw", null, 1, "USD", _today);
        var notListed = SupplierPricing.Find(list, "product-cable", null, 1, "USD", _today);
        var noList = SupplierPricing.Find(null, "product-fw", null, 10, "USD", _today);

        // Assert
        Assert.Null(belowTheBreak);
        Assert.Null(expired);
        Assert.Null(notListed);
        Assert.Null(noList);
    }

    [Fact]
    public void Find_VariantPrice_WinsOverTheProducts()
    {
        // Arrange
        var list = List("USD", Price("product-shirt", 1, 10m), Price("product-shirt", 1, 9m, variantId: "large"));

        // Act
        var large = SupplierPricing.Find(list, "product-shirt", "large", 1, "USD", _today);
        var small = SupplierPricing.Find(list, "product-shirt", "small", 1, "USD", _today);

        // Assert
        Assert.Equal(9m, large?.UnitCost);
        Assert.Equal(10m, small?.UnitCost);
    }

    [Fact]
    public async Task PurchaseOrderFromRequisitions_TakesTheSuppliersPrices()
    {
        // Arrange: Northwind prices firewalls at 600, 550 from three units (delivered in 2 days); the switch is not on
        // its list. Two requisitions ask for three firewalls between them, and a switch.
        await _store.AddItemAsync("fw", "FW-100");
        await _store.AddItemAsync("sw", "SW-24");
        await SaveListAsync("acc-northwind", "USD", Price("product-fw", 1, 600m), Price("product-fw", 3, 550m, leadTimeDays: 2));
        var first = await CreateRequisitionAsync(("fw", 2, "acc-northwind"));
        var second = await CreateRequisitionAsync(("fw", 1, "acc-northwind"), ("sw", 1, "acc-northwind"));

        // Act
        var result = await OrderAsync(first, second);

        // Assert: one order; the firewalls cost the three-unit price, the switch keeps the requisition's estimate, and
        // the stock is expected after the longest lead time (the supplier's 5 days for the switch).
        Assert.Empty(result.Errors);
        var order = Assert.Single(result.PurchaseOrders);
        Assert.Equal("acc-northwind", order.SupplierAccountId);
        Assert.Equal([550m, 550m], order.Lines.Where(line => line.StockItemId == "fw").Select(line => line.UnitCost));
        Assert.Equal(10m, order.Lines.Single(line => line.StockItemId == "sw").UnitCost);
        Assert.Equal(new DateTime(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc), order.ExpectedUtc);
    }

    [Fact]
    public async Task PurchaseOrderFromRequisitions_LineWithoutSupplier_TakesTheCheapestValidPrice()
    {
        // Arrange: Contoso is cheapest in dollars; Fabrikam is cheaper but in euros, and an older Northwind price expired.
        await _store.AddItemAsync("fw", "FW-100");
        await SaveListAsync("acc-northwind", "USD", Price("product-fw", 1, 600m), Price("product-fw", 1, 400m, validTo: new DateOnly(2026, 6, 30)));
        await SaveListAsync("acc-contoso", "USD", Price("product-fw", 1, 580m));
        await SaveListAsync("acc-fabrikam", "EUR", Price("product-fw", 1, 500m));
        var requisition = await CreateRequisitionAsync(("fw", 2, null));

        // Act
        var result = await OrderAsync(requisition);

        // Assert
        Assert.Empty(result.Errors);
        var order = Assert.Single(result.PurchaseOrders);
        Assert.Equal(("acc-contoso", "Contoso Supply"), (order.SupplierAccountId, order.Supplier));
        Assert.Equal(580m, Assert.Single(order.Lines).UnitCost);
        Assert.Equal("acc-contoso", Assert.Single(result.Requisitions).Lines[0].SupplierAccountId);
    }

    [Fact]
    public async Task PurchaseOrderFromRequisitions_PriceInAnotherCurrency_KeepsTheEstimate()
    {
        // Arrange: the requisition is in dollars, Fabrikam prices in euros.
        await _store.AddItemAsync("fw", "FW-100");
        await SaveListAsync("acc-fabrikam", "EUR", Price("product-fw", 1, 500m));
        var requisition = await CreateRequisitionAsync(("fw", 1, "acc-fabrikam"));

        // Act
        var result = await OrderAsync(requisition);

        // Assert: no price, and the supplier's own lead time.
        var order = Assert.Single(result.PurchaseOrders);
        Assert.Equal(10m, Assert.Single(order.Lines).UnitCost);
        Assert.Equal(new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc), order.ExpectedUtc);
    }

    [Fact]
    public async Task PriceOrder_AddedLineAndQuantityChange_FollowThePrice_TypedCostIsKept()
    {
        // Arrange: a draft from Northwind with a firewall at its list price and a switch at a cost the buyer typed.
        await _store.AddItemAsync("fw", "FW-100");
        await _store.AddItemAsync("sw", "SW-24");
        await _store.AddItemAsync("ap", "AP-6");
        await SaveListAsync("acc-northwind", "USD", Price("product-fw", 1, 600m), Price("product-fw", 3, 550m), Price("product-sw", 1, 90m), Price("product-sw", 5, 80m), Price("product-ap", 1, 120m));
        var order = new PurchaseOrder
        {
            ItemId = "po-1",
            SupplierAccountId = "acc-northwind",
            Currency = "USD",
            Status = PurchaseOrderStatus.Draft,
            Lines =
            [
                new PurchaseOrderLine { LineId = "l-fw", StockItemId = "fw", Ordered = 1, UnitCost = 600m },
                new PurchaseOrderLine { LineId = "l-sw", StockItemId = "sw", Ordered = 1, UnitCost = 85m },
            ],
        };
        var before = SupplierPricing.Snapshot(order);

        // Act: three firewalls, five switches, and an access point added.
        order.Lines[0].Ordered = 3;
        order.Lines[1].Ordered = 5;
        order.Lines.Add(new PurchaseOrderLine { LineId = "l-ap", StockItemId = "ap", Ordered = 1 });
        SupplierPricingResult result;

        await using (var session = _store.Store.CreateSession())
        {
            result = await Prices(session).PriceOrderAsync(order, before, TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal(2, result.Priced);
        Assert.Equal([550m, 85m, 120m], order.Lines.Select(line => line.UnitCost));
        Assert.Equal(5, result.LeadTimeDays);
    }

    [Fact]
    public async Task PriceRequisitionLine_TakesTheSuppliersPrice()
    {
        // Arrange
        var item = await _store.AddItemAsync("fw", "FW-100");
        await SaveListAsync("acc-northwind", "USD", Price("product-fw", 1, 600m), Price("product-fw", 5, 560m));
        var requisition = new PurchaseRequisition { Currency = "USD" };
        var line = new PurchaseRequisitionLine { StockItemId = "fw", Quantity = 5, SupplierAccountId = "acc-northwind", Supplier = "Northwind Traders" };

        // Act
        SupplierQuote quote;

        await using (var session = _store.Store.CreateSession())
        {
            quote = await Prices(session).PriceRequisitionLineAsync(requisition, line, item, TestContext.Current.CancellationToken);
        }

        // Assert: the price's own lead time is not set, so the supplier's.
        Assert.Equal(560m, line.UnitCost);
        Assert.Equal(5, quote.LeadTimeDays);
    }

    [Fact]
    public async Task Rules_SkuFindsTheProduct_AndBadPricesAreRefused()
    {
        // Arrange
        await _store.AddItemAsync("fw", "FW-100");
        var good = List("usd", new SupplierPrice { Sku = "FW-100", UnitCost = 600m });
        var bad = List(
            null,
            new SupplierPrice { Sku = "NOPE", UnitCost = 1m },
            Price("product-fw", 0, -1m, validFrom: new DateOnly(2026, 12, 1), validTo: new DateOnly(2026, 11, 1), leadTimeDays: 400),
            Price("product-fw", 2, 5m),
            Price("product-fw", 2, 6m));
        bad.SupplierAccountId = null;

        // Act
        await using var session = _store.Store.CreateSession();
        var manager = Manager(session);
        var goodResult = await manager.ValidateAsync(good, TestContext.Current.CancellationToken);
        var badResult = await manager.ValidateAsync(bad, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(goodResult.Succeeded);
        Assert.Equal(("product-fw", "FW-100", "fw", "USD"), (good.Prices[0].ProductId, good.Prices[0].Sku, good.Prices[0].Title, good.Currency));

        var errors = badResult.Errors.Select(error => error.ErrorMessage).ToArray();
        Assert.Contains("Choose the supplier the prices are from.", errors);
        Assert.Contains("Set the supplier's currency, such as USD, before adding prices.", errors);
        Assert.Contains("No product counted in stock has the SKU NOPE.", errors);
        Assert.Contains("The price of fw starts at one unit or more.", errors);
        Assert.Contains("A cost can't be negative.", errors);
        Assert.Contains("The price of fw ends before it starts.", errors);
        Assert.Contains("The lead time is from 0 to 365 days.", errors);
        Assert.Contains("fw has two prices from 2 units for the same days. Keep one.", errors);
    }

    [Fact]
    public async Task RecipeStep_CreatesThenReplacesTheSuppliersList_AndRefusesABadOne()
    {
        // Arrange
        await _store.AddItemAsync("fw", "FW-100");
        var first = Step(("acc-northwind", "USD", "FW-100", 600m, 1));
        var second = Step(("acc-northwind", "USD", "FW-100", 550m, 3));
        var bad = Step(("acc-contoso", "USD", "NOPE", 1m, 1));

        // Act
        IList<string> firstErrors;
        IList<string> secondErrors;
        IList<string> badErrors;

        await using (var session = _store.Store.CreateSession())
        {
            firstErrors = await RecipeRoundTrip.RunAsync(new SupplierPricesRecipeStep(Manager(session), new SupplierPriceListStore(session)), first);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.Store.CreateSession())
        {
            secondErrors = await RecipeRoundTrip.RunAsync(new SupplierPricesRecipeStep(Manager(session), new SupplierPriceListStore(session)), second);
            badErrors = await RecipeRoundTrip.RunAsync(new SupplierPricesRecipeStep(Manager(session), new SupplierPriceListStore(session)), bad);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Empty(firstErrors);
        Assert.Empty(secondErrors);
        Assert.Contains("No product counted in stock has the SKU NOPE.", badErrors);

        await using var check = _store.Store.CreateSession();
        var lists = await new SupplierPriceListStore(check).GetAllAsync(TestContext.Current.CancellationToken);
        var list = Assert.Single(lists);
        var price = Assert.Single(list.Prices);
        Assert.Equal(("acc-northwind", "USD", "product-fw", 550m, 3), (list.SupplierAccountId, list.Currency, price.ProductId, price.UnitCost, price.MinQuantity));
    }

    [Fact]
    public async Task Deployment_ExportThenImport_GivesTheSameList()
    {
        // Arrange
        await _store.AddItemAsync("fw", "FW-100");
        await SaveListAsync("acc-northwind", "USD", Price("product-fw", 1, 600m, validFrom: new DateOnly(2026, 11, 1), leadTimeDays: 4), Price("product-fw", 10, 560m));
        await using var other = await ProcurementTestStore.CreateAsync();
        await other.AddItemAsync("fw", "FW-100");

        // Act
        JsonObject step;

        await using (var session = _store.Store.CreateSession())
        {
            step = await RecipeRoundTrip.ExportAsync(new SupplierPricesDeploymentSource(Manager(session)), new SupplierPricesDeploymentStep());
        }

        IList<string> errors;

        await using (var session = other.Store.CreateSession())
        {
            errors = await RecipeRoundTrip.RunAsync(new SupplierPricesRecipeStep(Manager(session), new SupplierPriceListStore(session)), step);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Empty(errors);
        await using var check = other.Store.CreateSession();
        var imported = await new SupplierPriceListStore(check).FindBySupplierAsync("acc-northwind", TestContext.Current.CancellationToken);
        Assert.NotNull(imported);
        Assert.Equal(
            [("product-fw", 1, 600m, (DateOnly?)new DateOnly(2026, 11, 1), (int?)4), ("product-fw", 10, 560m, null, null)],
            imported.Prices.Select(price => (price.ProductId, price.MinQuantity, price.UnitCost, price.ValidFrom, price.LeadTimeDays)));
    }

    private static SupplierPriceList List(string currency, params SupplierPrice[] prices)
        => new() { ItemId = Guid.NewGuid().ToString("n")[..26], SupplierAccountId = "acc-northwind", Currency = currency, Prices = [.. prices] };

    private static SupplierPrice Price(string productId, int minQuantity, decimal unitCost, DateOnly? validFrom = null, DateOnly? validTo = null, string variantId = null, int? leadTimeDays = null)
        => new() { ProductId = productId, VariantId = variantId, MinQuantity = minQuantity, UnitCost = unitCost, ValidFrom = validFrom, ValidTo = validTo, LeadTimeDays = leadTimeDays };

    private static JsonObject Step(params (string Supplier, string Currency, string Sku, decimal UnitCost, int MinQuantity)[] lists)
        => new()
        {
            ["name"] = "SupplierPrices",
            [SupplierPricesRecipeStep.EntriesName] = new JsonArray([.. lists.Select(list => (JsonNode)new JsonObject
            {
                ["SupplierAccountId"] = list.Supplier,
                ["Currency"] = list.Currency,
                ["Prices"] = new JsonArray(new JsonObject { ["Sku"] = list.Sku, ["UnitCost"] = list.UnitCost, ["MinQuantity"] = list.MinQuantity }),
            })]),
        };

    private static SupplierPriceListManager Manager(ISession session)
        => new(
            new SupplierPriceListStore(session),
            [new SupplierPriceListHandler(new StockItemStore(session), ProcurementTestStore.Clock(), new PassThroughStringLocalizer<SupplierPriceListHandler>())],
            NullLogger<CatalogManager<SupplierPriceList>>.Instance);

    private SupplierPriceService Prices(ISession session)
    {
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(clock => clock.GetLocalNowAsync()).ReturnsAsync(new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.FromHours(-5)));

        return new SupplierPriceService(new SupplierPriceListStore(session), _suppliers.Object, new StockItemStore(session), localClock.Object);
    }

    private async Task SaveListAsync(string supplierAccountId, string currency, params SupplierPrice[] prices)
    {
        await using var session = _store.Store.CreateSession();
        var manager = Manager(session);
        var list = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        list.SupplierAccountId = supplierAccountId;
        list.Currency = currency;
        list.Prices = [.. prices];

        var validation = await manager.ValidateAsync(list, TestContext.Current.CancellationToken);
        Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        await manager.CreateAsync(list, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string> CreateRequisitionAsync(params (string StockItemId, int Quantity, string SupplierAccountId)[] lines)
    {
        await using var session = _store.Store.CreateSession();
        var services = _store.Open(session);
        var requisition = await services.Requisitions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        requisition.Title = "Office refresh";
        requisition.Status = PurchaseRequisitionStatus.Submitted;
        requisition.Currency = "USD";
        requisition.Lines = [.. lines.Select(line => new PurchaseRequisitionLine
        {
            StockItemId = line.StockItemId,
            Quantity = line.Quantity,
            UnitCost = 10m,
            SupplierAccountId = line.SupplierAccountId,
            Supplier = line.SupplierAccountId is null ? null : line.SupplierAccountId,
        })];

        Assert.True((await services.Requisitions.ValidateAsync(requisition, TestContext.Current.CancellationToken)).Succeeded);
        await services.Requisitions.CreateAsync(requisition, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return requisition.ItemId;
    }

    private async Task<PurchaseRequisitionOrderResult> OrderAsync(params string[] requisitionIds)
    {
        await using var session = _store.Store.CreateSession();
        var services = _store.Open(session, prices: Prices(session));
        var result = await services.Service.CreatePurchaseOrdersAsync(requisitionIds, ProcurementTestStore.Buyer, TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }
}
