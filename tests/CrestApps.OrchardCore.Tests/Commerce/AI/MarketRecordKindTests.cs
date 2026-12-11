using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Markets;
using CrestApps.OrchardCore.Markets.Drivers;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using MarketsAIToolsStartup = CrestApps.OrchardCore.Markets.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// Markets are a writable record kind under Manage markets: <c>saveRecord</c> replays the market editor, which now lives on
/// a display driver of the market itself and checks the market's rules as the page does (a country in one market only, a
/// three-letter currency, a positive rate, one of the site's languages), and <c>deleteRecord</c> removes a market as the
/// page's Delete button does.
/// </summary>
public sealed class MarketRecordKindTests
{
    private readonly List<Market> _markets =
    [
        new Market { ItemId = "eu", Name = "Europe", Countries = ["DE", "AT"], Currency = "EUR", ExchangeRate = 0.9m, IsEnabled = true },
    ];

    [Fact]
    public void TheKind_IsWritable_WithTheMarketsPermission_ForTheFeature_WhenTheAIFeatureIsOn()
    {
        // Arrange
        using var services = Build();

        // Act
        var kind = RecordToolHarness.Kinds(services).Value.Kinds["market"];
        var required = typeof(MarketsAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = typeof(MarketsAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        // Assert
        Assert.True(kind.CanWrite);
        Assert.Equal(MarketsPermissions.ManageMarkets.Name, kind.Permission.Name);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(MarketsConstants.Feature, feature.FeatureName);
    }

    [Fact]
    public async Task SaveRecord_AddsAMarket_WithTheEditorsNormalization()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "market",
            ["values"] = JsonNode.Parse("""{ "Name": "United Kingdom", "Countries": "gb", "Currency": "gbp", "ExchangeRate": 0.8, "Rounding": "EndIn99", "Culture": "en-GB", "PricesIncludeTax": true, "IsEnabled": true }"""),
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var created = _markets.Single(market => market.Name == "United Kingdom");

        Assert.True(json.GetProperty("saved").GetBoolean(), result);
        Assert.Equal(["GB"], created.Countries);
        Assert.Equal("GBP", created.Currency);
        Assert.Equal(0.8m, created.ExchangeRate);
        Assert.Equal(MarketPriceRounding.EndIn99, created.Rounding);
        Assert.True(created.PricesIncludeTax);
        Assert.False(string.IsNullOrEmpty(created.ItemId));
    }

    [Theory]
    [InlineData("""{ "Name": "Austria", "Countries": "AT", "Currency": "EUR", "ExchangeRate": 1 }""", "AT is already in the market Europe")]
    [InlineData("""{ "Name": "Japan", "Countries": "JP", "Currency": "JPYEN", "ExchangeRate": 1 }""", "three-letter currency code")]
    [InlineData("""{ "Name": "Japan", "Countries": "JP", "Currency": "JPY", "ExchangeRate": 0 }""", "one unit of the store's currency")]
    [InlineData("""{ "Name": "Japan", "Countries": "JP", "Currency": "JPY", "ExchangeRate": 150, "Culture": "ja-JP" }""", "one of the site's languages")]
    public async Task SaveRecord_RefusesWhatThePageRefuses(string values, string expected)
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "market",
            ["values"] = JsonNode.Parse(values),
        });

        // Assert
        Assert.DoesNotContain("\"saved\":true", result);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Single(_markets);
    }

    [Fact]
    public async Task SaveRecord_ChangesAMarket_KeepingItsOwnCountries()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "market",
            ["id"] = "eu",
            ["values"] = JsonNode.Parse("""{ "Countries": "DE, AT, FR", "ExchangeRate": 0.95 }"""),
        });

        // Assert
        Assert.Contains("\"saved\":true", result);
        Assert.Equal(["DE", "AT", "FR"], _markets[0].Countries);
        Assert.Equal(0.95m, _markets[0].ExchangeRate);
        Assert.Equal("Europe", _markets[0].Name);
    }

    [Fact]
    public async Task SaveRecord_WithoutTheMarketsPermission_SavesNothing()
    {
        // Arrange
        using var services = Build((permission, _) => permission.Name != MarketsPermissions.ManageMarkets.Name);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "market",
            ["values"] = JsonNode.Parse("""{ "Name": "Japan", "Countries": "JP", "Currency": "JPY", "ExchangeRate": 150 }"""),
        });

        // Assert
        Assert.DoesNotContain("\"saved\":true", result);
        Assert.Single(_markets);
    }

    [Fact]
    public async Task DeleteRecord_RemovesTheMarket()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "market",
            ["ids"] = new[] { "eu" },
        });

        // Assert
        Assert.Contains("\"deleted\"", result);
        Assert.Empty(_markets);
    }

    private ServiceProvider Build(Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        var store = new Mock<IMarketStore>();

        store.Setup(markets => markets.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyCollection<Market>>(_markets.ToList()));
        store.Setup(markets => markets.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_markets.FirstOrDefault(market => market.ItemId == id)));
        store.Setup(markets => markets.CreateAsync(It.IsAny<Market>(), It.IsAny<CancellationToken>()))
            .Callback((Market market, CancellationToken _) => _markets.Add(market))
            .Returns(ValueTask.CompletedTask);
        store.Setup(markets => markets.UpdateAsync(It.IsAny<Market>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);
        store.Setup(markets => markets.DeleteAsync(It.IsAny<Market>(), It.IsAny<CancellationToken>()))
            .Returns((Market market, CancellationToken _) => ValueTask.FromResult(_markets.Remove(market)));

        var localization = new Mock<ILocalizationService>();
        localization.Setup(service => service.GetSupportedCulturesAsync()).ReturnsAsync(["en-US", "en-GB", "de-DE"]);

        var currency = new Mock<IShopperCurrency>();
        currency.Setup(service => service.GetStoreCurrencyAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult("USD"));

        services.AddLogging();
        services.AddLocalization();
        services.AddMvcCore().AddDataAnnotations();
        services.AddEditorDisplayManagement();
        services.AddScoped<AIRecordScopeChanges>();
        services.AddSingleton(store.Object);
        services.AddSingleton(localization.Object);
        services.AddSingleton(currency.Object);
        services.AddSingleton<global::OrchardCore.Modules.IClock>(new TestClock(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        services.AddScoped<MarketRules>();
        services.AddScoped<IDisplayDriver<Market>, MarketEditDisplayDriver>();

        new MarketsAIToolsStartup(new RecordTestLocalizer<MarketsAIToolsStartup>()).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
