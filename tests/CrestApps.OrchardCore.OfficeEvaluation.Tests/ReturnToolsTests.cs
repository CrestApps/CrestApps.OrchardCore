using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Goods that come back, as the store manager of the reference company takes them back through the tools.
/// </summary>
public sealed class ReturnToolsTests : IClassFixture<OfficeSiteFixture>
{
    private const string StoreManager = "marisol.vega";

    private readonly OfficeSite _site;

    public ReturnToolsTests(OfficeSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _site = fixture.Site;
    }

    [Theory]
    [InlineData("reed hammer", "10159")]
    [InlineData("Dana bracket", "10149")]
    [InlineData("dana.reed@example.com OF-1060", "10069")]
    [InlineData("10160", "10160")]
    [InlineData("reed plywood", "")]
    public async Task AnOrder_IsFoundByWhoBoughtWhat(string search, string expected)
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);

        // Act
        var found = await CallAsync(marisol, "listOrders", new JsonObject { ["search"] = search });

        // Assert
        Assert.Equal(expected, string.Join('|', found["items"].AsArray().Select(order => order["number"].GetValue<string>())));
    }

    [Fact]
    public async Task SomebodyWithoutAReceipt_BringsGoodsBack()
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);

        // Act
        var tooLate = await marisol.CallAsync("createOrderReturn", new JsonObject
        {
            ["orderNumber"] = "10131",
            ["lines"] = new JsonArray(new JsonObject { ["sku"] = "TL-3024", ["quantity"] = 2, ["reason"] = "changed my mind" }),
        });
        var unknownReason = await marisol.CallAsync("createOrderReturn", new JsonObject
        {
            ["orderNumber"] = "10159",
            ["lines"] = new JsonArray(new JsonObject { ["sku"] = "TL-3020", ["quantity"] = 1, ["reason"] = "Too heavy" }),
        });
        var made = await CallAsync(marisol, "createOrderReturn", new JsonObject
        {
            ["orderNumber"] = "10159",
            ["lines"] = new JsonArray(new JsonObject { ["sku"] = "TL-3020", ["quantity"] = 1, ["reason"] = "Changed my mind" }),
            ["comment"] = "No receipt.",
        });
        var received = await CallAsync(marisol, "receiveOrderReturn", new JsonObject { ["returnId"] = made["id"].GetValue<string>(), ["restockAll"] = true });
        var again = await marisol.CallAsync("createOrderReturn", new JsonObject
        {
            ["orderNumber"] = "10159",
            ["lines"] = new JsonArray(new JsonObject { ["sku"] = "TL-3020", ["quantity"] = 2, ["reason"] = "Other" }),
        });

        // Assert
        Assert.Contains("paid on 2026-10-19", tooLate, StringComparison.Ordinal);
        Assert.Contains("must be one of: ", unknownReason, StringComparison.Ordinal);
        Assert.Equal(("requested", "Dana Reed"), (made["status"].GetValue<string>(), made["customer"].GetValue<string>()));
        Assert.Equal("received", received["status"].GetValue<string>());
        Assert.Contains("only 1 of Claw hammer", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReturnOfAnOrderWithACoupon_IsWorthWhatWasPaid()
    {
        // Arrange
        var marisol = new PersonaToolCaller(_site, StoreManager);
        var listed = await CallAsync(marisol, "listOrderReturns", new JsonObject { ["search"] = "10168" });

        // Act
        var read = await CallAsync(marisol, "getOrderReturn", new JsonObject { ["returnId"] = listed["items"][0]["id"].GetValue<string>() });

        // Assert: two of four chairs of an order that had 20 off.
        Assert.Contains("319.94", read.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("328", read.ToJsonString(), StringComparison.Ordinal);
    }

    private static async Task<JsonNode> CallAsync(PersonaToolCaller caller, string tool, JsonObject arguments)
    {
        Assert.True(await caller.IsPermittedAsync(tool, arguments), $"{tool} is not permitted.");

        var result = await caller.CallAsync(tool, arguments);

        Assert.True(result.StartsWith('{'), $"{tool}: {result}");

        return JsonNode.Parse(result);
    }
}
