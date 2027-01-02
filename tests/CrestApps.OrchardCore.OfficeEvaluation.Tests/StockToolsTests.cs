using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Stock and purchase orders, as the store manager of the reference company works with them through the tools.
/// </summary>
public sealed class StockToolsTests : IClassFixture<OfficeSiteFixture>
{
    private const string StoreManager = "marisol.vega";

    private readonly OfficeSite _site;

    public StockToolsTests(OfficeSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _site = fixture.Site;
    }

    [Fact]
    public async Task WhatToOrder_FollowsFromTheLowItemsAlone()
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);
        var expected = new ReferenceAnswers(ReferenceTables.Load()).Sales.Reorder;

        // Act
        var low = await CallAsync(marisol, "listStockItems", new JsonObject { ["filter"] = "low", ["pageSize"] = 50 });

        // Assert
        var toOrder = low["items"].AsArray()
            .Select(item => (Sku: item["sku"].GetValue<string>(), Quantity: QuantityToOrder(item)))
            .Where(line => line.Quantity > 0)
            .Order()
            .ToArray();

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, toOrder.Length);
        Assert.Equal(expected.Sum(line => line.Quantity), toOrder.Sum(line => line.Quantity));
        Assert.All(low["items"].AsArray(), item => Assert.False(string.IsNullOrEmpty(item["productFields"]["Supplier"].GetValue<string>())));
    }

    [Fact]
    public async Task AnItemShowsTheDeliveryItWaitsFor()
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);

        // Act
        var paper = (await CallAsync(marisol, "getStockItem", new JsonObject { ["sku"] = "OF-1001" }))["item"];
        var kits = (await CallAsync(marisol, "getStockItem", new JsonObject { ["sku"] = "SF-6010" }))["item"];

        // Assert
        var delivery = Assert.Single(paper["incoming"].AsArray());

        Assert.Equal(("PO-2118", "Atlas Office Wholesale", 80, "2026-12-09"), (delivery["purchaseOrder"].GetValue<string>(), delivery["supplier"].GetValue<string>(), delivery["quantity"].GetValue<int>(), delivery["expectedDate"].GetValue<string>()));
        Assert.Equal(12, kits["incomingUnits"].GetValue<int>());
        Assert.Equal(10, paper["productFields"]["Units per supplier pack"].GetValue<int>());
        Assert.False(paper["productFields"]["Discontinued"].GetValue<bool>());
    }

    [Theory]
    [InlineData("copy paper Atlas", "PO-2118")]
    [InlineData("OF-1001", "PO-2118")]
    [InlineData("first aid summit", "PO-2120")]
    [InlineData("PO-2112", "PO-2112")]
    [InlineData("paper gloves", "")]
    public async Task APurchaseOrder_IsFoundByWhatIsOnItAndWhoItComesFrom(string search, string expected)
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);

        // Act
        var found = await CallAsync(marisol, "listPurchaseOrders", new JsonObject { ["search"] = search });

        // Assert
        Assert.Equal(expected, string.Join('|', found["items"].AsArray().Select(order => order["number"].GetValue<string>())));
    }

    [Fact]
    public async Task StockItems_AreFoundByWordsInAnyOrder()
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);

        // Act
        var found = await CallAsync(marisol, "listStockItems", new JsonObject { ["query"] = "case paper" });

        // Assert
        Assert.Contains("OF-1001", found["items"].AsArray().Select(item => item["sku"].GetValue<string>()));
        Assert.All(found["items"].AsArray(), item => Assert.Contains("paper", item["title"].GetValue<string>(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ANewOrderStartedFromLowStock_LeavesOutWhatIsOnItsWay_InTheStoresCurrency()
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);

        // Act
        var order = (await CallAsync(marisol, "savePurchaseOrder", new JsonObject { ["supplier"] = "Atlas Office Wholesale", ["startWithLowStock"] = true }))["purchaseOrder"];

        // Assert
        Assert.Equal("USD", order["currency"].GetValue<string>());
        Assert.NotEmpty(order["lines"].AsArray());
        Assert.DoesNotContain("OF-1001", order["lines"].AsArray().Select(line => line["sku"].GetValue<string>()));
    }

    private static int QuantityToOrder(JsonNode item)
    {
        var fields = item["productFields"];
        var missing = (item["lowStockThreshold"].GetValue<int>() * SalesAnswers.ReorderFactor) - item["available"].GetValue<int>() - item["incomingUnits"].GetValue<int>();

        if (missing <= 0 || fields["Discontinued"].GetValue<bool>())
        {
            return 0;
        }

        var pack = fields["Units per supplier pack"]?.GetValue<int>() ?? 1;
        var minimum = fields["Supplier's minimum order, in units"]?.GetValue<int>() ?? 0;

        return (Math.Max(missing, minimum) + pack - 1) / pack * pack;
    }

    private static async Task<JsonNode> CallAsync(PersonaToolCaller caller, string tool, JsonObject arguments)
    {
        Assert.True(await caller.IsPermittedAsync(tool, arguments), $"{tool} is not permitted.");

        var result = await caller.CallAsync(tool, arguments);

        Assert.True(result.StartsWith('{'), $"{tool}: {result}");

        return JsonNode.Parse(result);
    }
}
