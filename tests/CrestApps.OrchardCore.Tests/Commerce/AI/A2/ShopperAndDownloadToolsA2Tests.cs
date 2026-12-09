using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Downloads;
using CrestApps.OrchardCore.Downloads.AI;
using CrestApps.OrchardCore.Downloads.Indexes;
using CrestApps.OrchardCore.Downloads.Models;
using CrestApps.OrchardCore.Downloads.Services;
using CrestApps.OrchardCore.Inventory.AI;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Feeds;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Commerce.AI.A2;

/// <summary>
/// <c>listMyDownloads</c> and <c>subscribeToStockAlert</c> (issue #1412, M6 and M8) against a real YesSql store, so the
/// entitlement and stock alert queries run: the downloads list shows only the caller's own files and never a per-file
/// <c>downloads/{token}</c> link, and a shopper, signed in or not, asks for a back-in-stock email with the product page
/// form's limits.
/// </summary>
public sealed class ShopperAndDownloadToolsA2Tests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-a2-tools-{Guid.NewGuid():N}.db");
    private readonly Mock<IOrderStore> _orders = new();
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new DownloadEntitlementIndexProvider()], DownloadsConstants.CollectionName);
        _store.RegisterIndexes([new StockItemIndexProvider(), new StockMovementIndexProvider(), new StockReservationIndexProvider(), new StockAlertIndexProvider()], InventoryConstants.CollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(DownloadsConstants.CollectionName, TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(InventoryConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var schema = new SchemaBuilder(_store.Configuration, transaction);
        await schema.CreateMapIndexTableAsync<DownloadEntitlementIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("OrderId", column => column.WithLength(26))
            .Column<string>("FileId", column => column.WithLength(26))
            .Column<DateTime>("CreatedUtc"),
            collection: DownloadsConstants.CollectionName);
        await new InventoryMigrations(Mock.Of<IContentDefinitionManager>()) { SchemaBuilder = schema }.CreateAsync();
        await new StockAlertMigrations { SchemaBuilder = schema }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        _cache.Dispose();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ListMyDownloads_RefusesACallerWhoIsNotSignedIn()
    {
        // Arrange
        await using var session = _store.CreateSession();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListMyDownloadsTool(), Build(session, signedIn: false), []);

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
        Assert.Empty(_orders.Invocations);
    }

    [Fact]
    public async Task ListMyDownloads_ListsTheCallersOwnFiles_AndNeverTheirDownloadLinks()
    {
        // Arrange
        await SaveAsync(
            Entitlement("ent-1", "order-1", "guide.pdf", createdUtc: _now.AddDays(-2)),
            Entitlement("ent-2", "order-1", "old.zip", createdUtc: _now.AddDays(-1), revoked: true),
            Entitlement("ent-3", "order-2", "someone-elses.pdf", createdUtc: _now));
        _orders.Setup(store => store.PageAsync(It.Is<OrderQuery>(query => query.UserId == AgentToolTestContext.UserId && query.Statuses.Contains(OrderStatus.Paid)), 0, AccountDownloadService.MaxOrders, It.IsAny<CancellationToken>()))
            .ReturnsAsync((1, new[] { new Order { ItemId = "order-1", OrderNumber = "1001", UserId = AgentToolTestContext.UserId, Status = OrderStatus.Paid } }));

        await using var session = _store.CreateSession();
        var services = Build(session);

        // What the Downloads page would link a working file to: the tool must never return it.
        var downloadService = services.GetRequiredService<DownloadService>();
        var pageLink = await downloadService.CreateUrlAsync((await downloadService.ListAsync("order-1", TestContext.Current.CancellationToken))[0]);
        var token = pageLink[(pageLink.LastIndexOf('/') + 1)..];

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListMyDownloadsTool(), services, []);
        var json = AgentToolTestContext.ReadJson(result);

        // Assert
        Assert.StartsWith("https://shop.test/downloads/", pageLink, StringComparison.Ordinal);
        var items = json.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        Assert.Equal("guide.pdf", items[0].GetProperty("fileName").GetString());
        Assert.True(items[0].GetProperty("works").GetBoolean());
        Assert.Equal(3, items[0].GetProperty("remaining").GetInt32());
        Assert.Equal("revoked", items[1].GetProperty("state").GetString());
        Assert.Equal("/account/downloads", json.GetProperty("downloadsPageUrl").GetString());
        Assert.DoesNotContain("someone-elses.pdf", result, StringComparison.Ordinal);
        Assert.DoesNotContain("downloads/", result.Replace("account/downloads", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain(token, result, StringComparison.Ordinal);
        Assert.DoesNotContain("ent-1", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubscribeToStockAlert_TakesAGuestsRequest_ForASoldOutVariant_ByTheStoresItemId()
    {
        // Arrange
        await AddItemAsync("cap", "red", onHand: 0);

        // Act
        string result;
        await using (var session = _store.CreateSession())
        {
            result = await AgentToolTestContext.InvokeAsync(new SubscribeToStockAlertTool(), Build(session, signedIn: false), new() { ["id"] = "cap-red", ["email"] = "sam@example.test" });
        }

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        Assert.True(json.GetProperty("subscribed").GetBoolean());
        var alert = Assert.Single(await ListAlertsAsync());
        Assert.Equal("cap", alert.ContentItemId);
        Assert.Equal("red", alert.VariantId);
        Assert.Equal("sam@example.test", alert.Email);
        Assert.Null(alert.UserId);
    }

    [Fact]
    public async Task SubscribeToStockAlert_KeepsASignedInShoppersRequestUnderTheirAccount_AndRefusesAnItemInStock()
    {
        // Arrange
        await AddItemAsync("cap", null, onHand: 0);
        await AddItemAsync("mug", null, onHand: 3);

        // Act
        string soldOut, inStock;
        await using (var session = _store.CreateSession())
        {
            var services = Build(session);
            soldOut = await AgentToolTestContext.InvokeAsync(new SubscribeToStockAlertTool(), services, new() { ["id"] = "cap", ["email"] = "sam@example.test" });
            inStock = await AgentToolTestContext.InvokeAsync(new SubscribeToStockAlertTool(), services, new() { ["id"] = "mug", ["email"] = "sam@example.test" });
        }

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(soldOut).GetProperty("subscribed").GetBoolean());
        var refused = AgentToolTestContext.ReadJson(inStock);
        Assert.False(refused.GetProperty("subscribed").GetBoolean());
        Assert.Equal("mug can be bought now.", refused.GetProperty("message").GetString());
        Assert.Equal(AgentToolTestContext.UserId, Assert.Single(await ListAlertsAsync()).UserId);
    }

    [Fact]
    public async Task SubscribeToStockAlert_LimitsTheRequestsOfOneVisitor_AndRefusesUndeclaredArguments()
    {
        // Arrange
        await AddItemAsync("cap", null, onHand: 0);

        // Act
        string last, unknown;
        await using (var session = _store.CreateSession())
        {
            var services = Build(session, signedIn: false);

            for (var i = 0; i < StockAlertRequestLimiter.MaxPerAddressPerHour; i++)
            {
                await AgentToolTestContext.InvokeAsync(new SubscribeToStockAlertTool(), services, new() { ["id"] = "cap", ["email"] = $"shopper{i}@example.test" });
            }

            last = await AgentToolTestContext.InvokeAsync(new SubscribeToStockAlertTool(), services, new() { ["id"] = "cap", ["email"] = "late@example.test" });
            unknown = await AgentToolTestContext.InvokeAsync(new SubscribeToStockAlertTool(), services, new() { ["id"] = "cap", ["email"] = "x@example.test", ["userId"] = "user-9" });
        }

        // Assert
        Assert.Equal("Nothing was saved: too many requests from here. Try again in an hour.", last);
        Assert.StartsWith("Nothing was done: 'userId' is not an argument of subscribeToStockAlert.", unknown, StringComparison.Ordinal);
        Assert.Equal(StockAlertRequestLimiter.MaxPerAddressPerHour, (await ListAlertsAsync()).Count);
    }

    private static DownloadEntitlement Entitlement(string id, string orderId, string fileName, DateTime createdUtc, bool revoked = false)
        => new()
        {
            ItemId = id,
            OrderId = orderId,
            OrderNumber = orderId == "order-1" ? "1001" : "2002",
            ProductId = "ebook",
            ProductTitle = "E-book",
            FileId = id + "-file",
            FileName = fileName,
            DownloadLimit = 5,
            DownloadCount = 2,
            ExpiresUtc = _now.AddDays(10),
            RevokedUtc = revoked ? _now.AddHours(-1) : null,
            CreatedUtc = createdUtc,
        };

    private async Task SaveAsync(params DownloadEntitlement[] entitlements)
    {
        await using var session = _store.CreateSession();

        foreach (var entitlement in entitlements)
        {
            await session.SaveAsync(entitlement, collection: DownloadsConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task AddItemAsync(string contentItemId, string variantId, int onHand)
    {
        await using var session = _store.CreateSession();
        await new StockItemStore(session).CreateAsync(new StockItem
        {
            ItemId = contentItemId + (variantId ?? string.Empty) + "-item",
            ContentItemId = contentItemId,
            VariantId = variantId,
            Title = contentItemId,
            OnHand = onHand,
        }, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<StockAlert>> ListAlertsAsync()
    {
        await using var session = _store.CreateSession();

        return [.. await session.Query<StockAlert, StockAlertIndex>(collection: InventoryConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken)];
    }

    private ServiceProvider Build(global::YesSql.ISession session, bool signedIn = true)
    {
        var services = AgentToolTestContext.CreateServices(signedIn);
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        var site = new Mock<ISite>();
        site.Setup(value => value.BaseUrl).Returns("https://shop.test");
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var resolver = new Mock<IProductItemIdResolver>();
        resolver.Setup(value => value.ResolveAsync("cap-red", It.IsAny<CancellationToken>())).ReturnsAsync(new ProductItemReference { ItemId = "cap-red", ContentItemId = "cap", VariantId = "red" });

        services.AddSingleton(clock.Object);
        services.AddSingleton(siteService.Object);
        services.AddSingleton(session);
        services.AddSingleton(_orders.Object);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton(Mock.Of<IDistributedLock>());
        services.AddSingleton<LinkGenerator>(new TemplateLinkGenerator((name, values) => name switch
        {
            DownloadsConstants.RouteNames.Download => "/downloads/" + Uri.EscapeDataString(values["token"]?.ToString() ?? string.Empty),
            ListMyDownloadsTool.DownloadsPageRouteName => "/account/downloads",
            _ => null,
        }));
        services.AddSingleton<SiteUrlGenerator>();
        services.AddSingleton<DownloadService>();
        services.AddSingleton<AccountDownloadService>();
        services.AddSingleton(resolver.Object);
        services.AddSingleton(new StockAlertRequestLimiter(_cache));
        services.AddSingleton(provider => new StockAlertService(
            session,
            new StockItemStore(session),
            Mock.Of<IContentManager>(),
            clock.Object,
            provider,
            Mock.Of<ICommerceEmailSender>(),
            new PassThroughStringLocalizer<StockAlertService>()));

        return services.BuildServiceProvider();
    }
}
