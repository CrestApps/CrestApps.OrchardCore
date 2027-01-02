using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Pins the rules Commerce › Purchase Orders moved into <see cref="PurchaseOrderRules"/>: when an order can change, its
/// number, its details, its lines while a draft and their costs after, and the low-stock lines a new order starts with.
/// </summary>
public sealed class PurchaseOrderRulesTests
{
    /// <summary>
    /// An order can change until it is received or canceled.
    /// </summary>
    [Theory]
    [InlineData(PurchaseOrderStatus.Draft, true)]
    [InlineData(PurchaseOrderStatus.Ordered, true)]
    [InlineData(PurchaseOrderStatus.PartiallyReceived, true)]
    [InlineData(PurchaseOrderStatus.Received, false)]
    [InlineData(PurchaseOrderStatus.Canceled, false)]
    public void CanChange_UntilReceivedOrCanceled(PurchaseOrderStatus status, bool expected)
    {
        // Arrange
        var order = new PurchaseOrder { Status = status };

        // Act
        var canChange = PurchaseOrderRules.CanChange(order);

        // Assert
        Assert.Equal(expected, canChange);
        Assert.False(PurchaseOrderRules.CanChange(null));
    }

    /// <summary>
    /// The number is PO-, the day, and five characters from the next number of the purchase order sequence.
    /// </summary>
    [Fact]
    public async Task NewNumberAsync_UsesTheDayAndTheLockedSequence()
    {
        // Arrange
        var sequence = new InMemoryNumberSequence();
        var now = new DateTime(2026, 11, 2, 23, 30, 0, DateTimeKind.Utc);

        // Act
        var first = await PurchaseOrderRules.NewNumberAsync(sequence, now, TestContext.Current.CancellationToken);
        var second = await PurchaseOrderRules.NewNumberAsync(sequence, now, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal($"PO-261102-{ReadableCodes.FromNumber(1, 5)}", first);
        Assert.Equal($"PO-261102-{ReadableCodes.FromNumber(2, 5)}", second);
        Assert.Equal(2, await sequence.GetLastAsync("Inventory.PurchaseOrder", TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The details are trimmed, blanks are stored as none, the currency is upper case, and the expected day is kept at
    /// noon UTC; a missing supplier is reported while the rest is still applied.
    /// </summary>
    [Fact]
    public void ApplyDetails_AppliesTheDetails_AndReportsAMissingSupplier()
    {
        // Arrange
        var order = new PurchaseOrder { Currency = "USD", SupplierEmail = "old@example.com", Note = "old" };
        var complete = new PurchaseOrder { Currency = "USD" };

        // Act
        var missing = PurchaseOrderRules.ApplyDetails(order, new PurchaseOrderDetails { Supplier = "  ", SupplierEmail = " ", Note = " ", Currency = " eur ", ExpectedDate = new DateTime(2026, 11, 9, 18, 45, 0) }, Locations());
        var given = PurchaseOrderRules.ApplyDetails(complete, new PurchaseOrderDetails { Supplier = " Acme ", SupplierEmail = " buy@acme.example ", Note = " Rush ", Currency = " " }, Locations());

        // Assert
        Assert.False(missing);
        Assert.Equal(string.Empty, order.Supplier);
        Assert.Null(order.SupplierEmail);
        Assert.Null(order.Note);
        Assert.Equal("EUR", order.Currency);
        Assert.Equal(new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc), order.ExpectedUtc);
        Assert.Equal(DateTimeKind.Utc, order.ExpectedUtc.Value.Kind);
        Assert.True(given);
        Assert.Equal("Acme", complete.Supplier);
        Assert.Equal("buy@acme.example", complete.SupplierEmail);
        Assert.Equal("Rush", complete.Note);
        Assert.Equal("USD", complete.Currency);
        Assert.Null(complete.ExpectedUtc);
    }

    /// <summary>
    /// The location changes only to a listed one, and only until some stock has arrived.
    /// </summary>
    [Fact]
    public void ApplyDetails_Location_ChangesOnlyToAListedOne_UntilStockArrived()
    {
        // Arrange
        var moved = new PurchaseOrder();
        var unlisted = new PurchaseOrder();
        var arrived = new PurchaseOrder { Lines = [new() { LineId = "l1", Ordered = 5, Received = 1 }] };

        // Act
        PurchaseOrderRules.ApplyDetails(moved, new PurchaseOrderDetails { Supplier = "Acme", LocationId = "shop-1" }, Locations());
        PurchaseOrderRules.ApplyDetails(unlisted, new PurchaseOrderDetails { Supplier = "Acme", LocationId = "nowhere" }, Locations());
        PurchaseOrderRules.ApplyDetails(arrived, new PurchaseOrderDetails { Supplier = "Acme", LocationId = "shop-1" }, Locations());

        // Assert
        Assert.Equal("shop-1", moved.LocationId);
        Assert.Equal(InventoryConstants.DefaultLocationId, unlisted.LocationId);
        Assert.Equal(InventoryConstants.DefaultLocationId, arrived.LocationId);
    }

    /// <summary>
    /// A draft's line can be removed, and its quantity and cost changed; a quantity out of range or a negative cost is
    /// refused for that line, keeping what it had, and an unknown line is skipped.
    /// </summary>
    [Fact]
    public async Task ApplyLinesAsync_Draft_ChangesRemovesAndRefusesLines()
    {
        // Arrange
        var order = Order(PurchaseOrderStatus.Draft, Line("keep", 2, 3m), Line("drop", 1, 1m), Line("zero", 4, 2m), Line("huge", 4, 2m), Line("negative", 4, 2m));
        PurchaseOrderLineChange[] changes =
        [
            new("keep", 10, null, false),
            new("drop", 1, 1m, true),
            new("zero", 0, 5m, false),
            new("huge", PurchaseOrderRules.MaxQuantity + 1, 5m, false),
            new("negative", 6, -1m, false),
            new("unknown", 1, 1m, false),
        ];

        // Act
        var problems = await PurchaseOrderRules.ApplyLinesAsync(order, changes, [], Items().Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
        [
            ("zero", PurchaseOrderLineProblemKind.Quantity),
            ("huge", PurchaseOrderLineProblemKind.Quantity),
            ("negative", PurchaseOrderLineProblemKind.NegativeCost),
        ], problems.Select(problem => (problem.Line.LineId, problem.Kind)));
        Assert.Equal(["keep", "zero", "huge", "negative"], order.Lines.Select(line => line.LineId));
        Assert.Equal((10, 0m), (order.Lines[0].Ordered, order.Lines[0].UnitCost));
        Assert.Equal((4, 5m), (order.Lines[1].Ordered, order.Lines[1].UnitCost));
        Assert.Equal((4, 5m), (order.Lines[2].Ordered, order.Lines[2].UnitCost));
        Assert.Equal((6, 2m), (order.Lines[3].Ordered, order.Lines[3].UnitCost));
    }

    /// <summary>
    /// Once ordered, only the costs change: a removal and a new quantity are ignored, and no stock item is added.
    /// </summary>
    [Fact]
    public async Task ApplyLinesAsync_Ordered_ChangesOnlyTheCosts()
    {
        // Arrange
        var order = Order(PurchaseOrderStatus.Ordered, Line("a", 2, 3m), Line("b", 1, 1m));
        var items = Items(Item("item-new", "Bolt"));

        // Act
        var problems = await PurchaseOrderRules.ApplyLinesAsync(order, [new("a", 9, 4.5m, true), new("b", 0, 2m, false)], ["item-new"], items.Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(problems);
        Assert.Equal(["a", "b"], order.Lines.Select(line => line.LineId));
        Assert.Equal((2, 4.5m), (order.Lines[0].Ordered, order.Lines[0].UnitCost));
        Assert.Equal((1, 2m), (order.Lines[1].Ordered, order.Lines[1].UnitCost));
        items.Verify(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Stock items are added to a draft once each, with one unit; an item already on the order, an archived or unknown
    /// item and a blank id are not added.
    /// </summary>
    [Fact]
    public async Task ApplyLinesAsync_AddsStockItemsToADraft_OnceEach()
    {
        // Arrange
        var order = Order(PurchaseOrderStatus.Draft, Line("existing", 2, 3m, stockItemId: "item-on-order"));
        var archived = Item("item-archived", "Old bolt");
        archived.Archived = true;
        var items = Items(Item("item-new", "Bolt", "BLT-1"), Item("item-on-order", "Nut"), archived);

        // Act
        var problems = await PurchaseOrderRules.ApplyLinesAsync(order, [], ["item-new", "", null, "item-new", "item-on-order", "item-archived", "item-unknown"], items.Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(problems);
        Assert.Equal(["item-on-order", "item-new"], order.Lines.Select(line => line.StockItemId));
        var added = order.Lines[1];
        Assert.Equal(("Bolt", "BLT-1", 1, 0m), (added.Title, added.Sku, added.Ordered, added.UnitCost));
        Assert.False(string.IsNullOrEmpty(added.LineId));
    }

    /// <summary>
    /// No stock item is added past <see cref="PurchaseOrderRules.MaxLines"/> lines.
    /// </summary>
    [Fact]
    public async Task ApplyLinesAsync_StopsAddingAtTheMostLines()
    {
        // Arrange
        var order = Order(PurchaseOrderStatus.Draft, [.. Enumerable.Range(1, PurchaseOrderRules.MaxLines - 1).Select(number => Line($"line-{number}", 1, 1m, stockItemId: $"stock-{number}"))]);
        var items = Items(Item("item-1", "One"), Item("item-2", "Two"));

        // Act
        await PurchaseOrderRules.ApplyLinesAsync(order, [], ["item-1", "item-2"], items.Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PurchaseOrderRules.MaxLines, order.Lines.Count);
        Assert.Equal("item-1", order.Lines[^1].StockItemId);
    }

    /// <summary>
    /// A new order starts with the items kept at its location that are at or below their threshold, each ordered up to
    /// twice the threshold; an item never stocked there is not low there.
    /// </summary>
    [Fact]
    public async Task LowStockLinesAsync_OrdersTheLowItemsAtTheLocation()
    {
        // Arrange
        var items = Paged(
        [
            Item("low", "Low", threshold: 5, levels: [("shop-1", 4, 2)]),
            Item("fine", "Fine", threshold: 5, levels: [("shop-1", 6, 0)]),
            Item("elsewhere", "Elsewhere", threshold: 5, levels: [(InventoryConstants.DefaultLocationId, 0, 0)]),
            Item("empty", "Empty", threshold: 0, levels: [("shop-1", 0, 0)]),
        ]);

        // Act
        var lines = await PurchaseOrderRules.LowStockLinesAsync(items.Object, NothingIncoming(), "shop-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([("low", 8), ("empty", 1)], lines.Select(line => (line.StockItemId, line.Ordered)));
        items.Verify(store => store.PageAsync(It.IsAny<StockItemQuery>(), 0, 500, It.IsAny<CancellationToken>()), Times.Once);
        items.Verify(store => store.PageAsync(It.IsAny<StockItemQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// What is on its way to the location counts as if it were there: an item it lifts above the threshold is left out,
    /// and another is ordered only for what is still missing. Units on their way to another location don't count.
    /// </summary>
    [Fact]
    public async Task LowStockLinesAsync_CountsWhatIsOnItsWay()
    {
        // Arrange
        var items = Paged(
        [
            Item("covered", "Covered", threshold: 5, levels: [("shop-1", 2, 0)]),
            Item("partly", "Partly", threshold: 5, levels: [("shop-1", 1, 0)]),
            Item("other-shop", "Other shop", threshold: 5, levels: [("shop-1", 1, 0)]),
        ]);
        var orders = new Mock<IPurchaseOrderStore>();
        orders
            .Setup(store => store.ListIncomingAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new IncomingStock("covered", 20, "po-1", "PO-1", "Acme", "shop-1", null),
                new IncomingStock("partly", 1, "po-1", "PO-1", "Acme", "shop-1", null),
                new IncomingStock("partly", 1, "po-2", "PO-2", "Acme", "shop-1", null),
                new IncomingStock("other-shop", 20, "po-3", "PO-3", "Acme", InventoryConstants.DefaultLocationId, null),
            ]);

        // Act
        var lines = await PurchaseOrderRules.LowStockLinesAsync(items.Object, orders.Object, "shop-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([("partly", 7), ("other-shop", 9)], lines.Select(line => (line.StockItemId, line.Ordered)));
    }

    /// <summary>
    /// At the default location, an item counted before there were locations, with none left, is kept there.
    /// </summary>
    [Fact]
    public async Task LowStockLinesAsync_ItemWithoutLocations_IsKeptAtTheDefault()
    {
        // Arrange
        var items = Paged([Item("legacy", "Legacy", threshold: 3)]);

        // Act
        var atDefault = await PurchaseOrderRules.LowStockLinesAsync(items.Object, NothingIncoming(), InventoryConstants.DefaultLocationId, TestContext.Current.CancellationToken);
        var atShop = await PurchaseOrderRules.LowStockLinesAsync(items.Object, NothingIncoming(), "shop-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([("legacy", 6)], atDefault.Select(line => (line.StockItemId, line.Ordered)));
        Assert.Empty(atShop);
    }

    /// <summary>
    /// The items are read 500 at a time until a page is short, and no more than <see cref="PurchaseOrderRules.MaxLines"/>
    /// lines are made.
    /// </summary>
    [Fact]
    public async Task LowStockLinesAsync_ReadsPagesAndStopsAtTheMostLines()
    {
        // Arrange
        var firstPage = Enumerable.Range(1, 500).Select(number => Item($"fine-{number}", "Fine", threshold: 1, levels: [("shop-1", 5, 0)])).ToList();
        var secondPage = new List<StockItem> { Item("low", "Low", threshold: 2, levels: [("shop-1", 1, 0)]) };
        var fullPage = Enumerable.Range(1, 500).Select(number => Item($"low-{number}", "Low", threshold: 2, levels: [("shop-1", 0, 0)])).ToList();
        var twoPages = new Mock<IStockItemStore>();
        twoPages.Setup(store => store.PageAsync(It.IsAny<StockItemQuery>(), 0, 500, It.IsAny<CancellationToken>())).Returns(Page(501, firstPage));
        twoPages.Setup(store => store.PageAsync(It.IsAny<StockItemQuery>(), 500, 500, It.IsAny<CancellationToken>())).Returns(Page(501, secondPage));
        var lowPage = new Mock<IStockItemStore>();
        lowPage.Setup(store => store.PageAsync(It.IsAny<StockItemQuery>(), 0, 500, It.IsAny<CancellationToken>())).Returns(Page(900, fullPage));

        // Act
        var fromTwoPages = await PurchaseOrderRules.LowStockLinesAsync(twoPages.Object, NothingIncoming(), "shop-1", TestContext.Current.CancellationToken);
        var capped = await PurchaseOrderRules.LowStockLinesAsync(lowPage.Object, NothingIncoming(), "shop-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([("low", 3)], fromTwoPages.Select(line => (line.StockItemId, line.Ordered)));
        twoPages.Verify(store => store.PageAsync(It.IsAny<StockItemQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Equal(PurchaseOrderRules.MaxLines, capped.Count);
        lowPage.Verify(store => store.PageAsync(It.IsAny<StockItemQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static IPurchaseOrderStore NothingIncoming()
    {
        var orders = new Mock<IPurchaseOrderStore>();
        orders
            .Setup(store => store.ListIncomingAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        return orders.Object;
    }

    private static List<InventoryLocation> Locations()
        => [new() { LocationId = InventoryConstants.DefaultLocationId, Name = "Warehouse" }, new() { LocationId = "shop-1", Name = "Shop" }];

    private static PurchaseOrder Order(PurchaseOrderStatus status, params PurchaseOrderLine[] lines)
        => new() { ItemId = "po-1", Status = status, Lines = [.. lines] };

    private static PurchaseOrderLine Line(string lineId, int ordered, decimal unitCost, string stockItemId = null)
        => new() { LineId = lineId, StockItemId = stockItemId ?? $"stock-{lineId}", Title = lineId, Ordered = ordered, UnitCost = unitCost };

    private static StockItem Item(string itemId, string title, string sku = null, int threshold = 0, (string LocationId, int OnHand, int Reserved)[] levels = null)
    {
        var item = new StockItem { ItemId = itemId, Title = title, Sku = sku, LowStockThreshold = threshold };

        foreach (var (locationId, onHand, reserved) in levels ?? [])
        {
            item.Levels.Add(new StockLocationLevel { LocationId = locationId, OnHand = onHand, Reserved = reserved });
        }

        item.OnHand = item.Levels.Sum(level => level.OnHand);
        item.Reserved = item.Levels.Sum(level => level.Reserved);

        return item;
    }

    private static Mock<IStockItemStore> Items(params StockItem[] items)
    {
        var store = new Mock<IStockItemStore>();
        store
            .Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(items.FirstOrDefault(item => item.ItemId == id)));

        return store;
    }

    private static Mock<IStockItemStore> Paged(List<StockItem> items)
    {
        var store = new Mock<IStockItemStore>();
        store
            .Setup(value => value.PageAsync(It.IsAny<StockItemQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((StockItemQuery _, int skip, int take, CancellationToken _) => Page(items.Count, [.. items.Skip(skip).Take(take)]));

        return store;
    }

    private static Task<(int Count, IReadOnlyList<StockItem> Items)> Page(int count, List<StockItem> items)
        => Task.FromResult<(int Count, IReadOnlyList<StockItem> Items)>((count, items));
}
