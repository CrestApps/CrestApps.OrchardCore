using CrestApps.OrchardCore.Markets.AI;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Products.AI;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Markets.AI;

/// <summary>
/// <c>setProductMarkets</c> (issue #1412, M3) stores a product's "Not sold in" markets as its card does, with
/// <c>EditContent</c> on the product, and refuses a market that does not exist; <c>setStoreMarket</c> (M8) gives any shopper
/// the link that switches their market, among the markets that are on, and never sets the market's cookie itself.
/// </summary>
public sealed class MarketsShopToolsTests
{
    private readonly List<Market> _markets =
    [
        new Market { ItemId = "eu", Name = "Europe", Countries = ["DE", "FR"], Currency = "EUR", ExchangeRate = 0.9m },
        new Market { ItemId = "uk", Name = "United Kingdom", Countries = ["GB"], Currency = "GBP", ExchangeRate = 0.8m },
        new Market { ItemId = "jp", Name = "Japan", Countries = ["JP"], Currency = "JPY", ExchangeRate = 150m, IsEnabled = false },
    ];

    [Fact]
    public async Task SetProductMarkets_StoresTheMarketsNamedByIdNameOrCountry()
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var json = CatalogToolHarness.Read(await AgentToolTestContext.InvokeAsync(new SetProductMarketsTool(), Build(harness), new() { ["contentItemId"] = "gadget", ["notSoldIn"] = new[] { "FR", "United Kingdom", "eu", "jp" } }));

        // Assert
        Assert.Equal(["eu", "uk", "jp"], harness.Product.GetOrCreate<ProductMarketsPart>().NotSoldIn);
        Assert.Equal(["update", "saveDraft"], harness.Actions);
        Assert.Equal(3, json.GetProperty("notSoldIn").GetArrayLength());
        Assert.Equal(0, json.GetProperty("soldIn").GetArrayLength());
    }

    [Fact]
    public async Task SetProductMarkets_RefusesAnUnknownMarket_AndOnlyShowsWhenTheListIsLeftOut()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Product.Weld(new ProductMarketsPart { NotSoldIn = ["uk"] });
        var services = Build(harness);

        // Act
        var unknown = await AgentToolTestContext.InvokeAsync(new SetProductMarketsTool(), services, new() { ["contentItemId"] = "gadget", ["notSoldIn"] = new[] { "Mars" } });
        var shown = CatalogToolHarness.Read(await AgentToolTestContext.InvokeAsync(new SetProductMarketsTool(), services, new() { ["contentItemId"] = "gadget" }));

        // Assert
        Assert.StartsWith("Nothing was changed: no market is 'Mars'.", unknown);
        Assert.Equal("uk", shown.GetProperty("notSoldIn")[0].GetProperty("id").GetString());
        Assert.Equal(["uk"], harness.Product.GetOrCreate<ProductMarketsPart>().NotSoldIn);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductMarkets_RefusesACallerWhoIsNotSignedInOrMayNotEditTheProduct()
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var anonymous = await AgentToolTestContext.InvokeAsync(new SetProductMarketsTool(), Build(harness, signedIn: false), new() { ["contentItemId"] = "gadget", ["notSoldIn"] = new[] { "eu" } });
        var refused = await AgentToolTestContext.InvokeAsync(new SetProductMarketsTool(), Build(harness, authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name), new() { ["contentItemId"] = "gadget", ["notSoldIn"] = new[] { "eu" } });

        // Assert
        Assert.Equal(MarketsAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(MarketsAIToolBase.NotAllowedMessage, refused);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetStoreMarket_GivesAShopperWhoIsNotSignedInTheSwitchLink_WithoutSettingACookie()
    {
        // Arrange
        var services = Build(new CatalogToolHarness(), signedIn: false);
        var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

        // Act
        var json = CatalogToolHarness.Read(await AgentToolTestContext.InvokeAsync(new SetStoreMarketTool(), services, new() { ["market"] = "de", ["returnUrl"] = "/products/mug" }));

        // Assert
        Assert.Equal("eu", json.GetProperty("market").GetProperty("id").GetString());
        Assert.Equal("/market/switch?marketId=eu&returnUrl=%2Fproducts%2Fmug", json.GetProperty("switchUrl").GetString());
        Assert.False(httpContext.Response.Headers.ContainsKey("Set-Cookie"));
    }

    [Fact]
    public async Task SetStoreMarket_ListsOnlyTheMarketsThatAreOn_AndRefusesAnotherSite()
    {
        // Arrange
        var services = Build(new CatalogToolHarness());

        // Act
        var list = CatalogToolHarness.Read(await AgentToolTestContext.InvokeAsync(new SetStoreMarketTool(), services, []));
        var off = await AgentToolTestContext.InvokeAsync(new SetStoreMarketTool(), services, new() { ["market"] = "Japan" });
        var elsewhere = await AgentToolTestContext.InvokeAsync(new SetStoreMarketTool(), services, new() { ["market"] = "eu", ["returnUrl"] = "https://evil.example/" });
        var none = CatalogToolHarness.Read(await AgentToolTestContext.InvokeAsync(new SetStoreMarketTool(), services, new() { ["market"] = "none" }));

        // Assert
        Assert.Equal(["eu", "uk"], list.GetProperty("markets").EnumerateArray().Select(market => market.GetProperty("id").GetString()));
        Assert.StartsWith("No market is 'Japan'.", off);
        Assert.StartsWith("Nothing was done: returnUrl must be a path of this site", elsewhere);
        Assert.Equal("/market/switch?marketId=", none.GetProperty("switchUrl").GetString());
    }

    private ServiceProvider Build(CatalogToolHarness harness, bool signedIn = true, Func<Permission, object, bool> authorize = null)
        => harness.Build(signedIn, authorize, services =>
        {
            var store = new Mock<IMarketStore>();
            store.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_markets);
            services.AddSingleton(store.Object);
            services.AddScoped(provider => new ShopperMarketService(store.Object, provider.GetRequiredService<IHttpContextAccessor>(), Mock.Of<ISiteService>()));
        });
}
