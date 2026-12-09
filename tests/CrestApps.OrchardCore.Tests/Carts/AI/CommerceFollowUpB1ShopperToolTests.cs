using CrestApps.OrchardCore.Carts.AI;
using CrestApps.OrchardCore.Carts.Wishlists;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Reviews;
using CrestApps.OrchardCore.Reviews.AI;
using CrestApps.OrchardCore.Reviews.Indexes;
using CrestApps.OrchardCore.Reviews.Migrations;
using CrestApps.OrchardCore.Reviews.Models;
using CrestApps.OrchardCore.Reviews.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Customers;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Carts.AI;

/// <summary>
/// The shopper tools of the follow-up to PR 1334 (issue #1412, group B1): the wishlist tools work on the signed-in
/// shopper's own wishlist and save only a product for sale, and a review is posted for the signed-in buyer only, with
/// Submit reviews, for a product they may review.
/// </summary>
public sealed class CommerceFollowUpB1ShopperToolTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-b1-reviews-{Guid.NewGuid():N}.db");
    private readonly InMemoryOrderStore _orders = new();
    private readonly Dictionary<string, Wishlist> _wishlists = [];
    private readonly Dictionary<string, ContentItem> _products = [];
    private readonly ReviewSettings _reviewSettings = new() { RequireApproval = true, BuyersOnly = true };
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new ProductReviewIndexProvider()], ReviewsConstants.CollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(ReviewsConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new ReviewMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        _products["mug"] = Product("mug", "Classic mug");
        _products["cap"] = Product("cap", "Contoso cap");
        _products["page"] = new ContentItem { ContentItemId = "page", DisplayText = "About us", ContentType = "Page" };

        // The signed-in caller bought the mug; someone else bought the cap.
        _orders.Orders.Add(new Order
        {
            ItemId = "order-1",
            UserId = AgentToolTestContext.UserId,
            Status = OrderStatus.Paid,
            CreatedUtc = _now.AddDays(-3),
            Lines = [new OrderLine { LineId = "l1", ContentItemId = "mug", Title = "Classic mug", Quantity = 1 }],
        });
        _orders.Orders.Add(new Order
        {
            ItemId = "order-2",
            UserId = "user-2",
            Status = OrderStatus.Paid,
            CreatedUtc = _now.AddDays(-3),
            Lines = [new OrderLine { LineId = "l1", ContentItemId = "cap", Title = "Contoso cap", Quantity = 1 }],
        });
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(ListMyWishlistTool.TheName)]
    [InlineData(UpdateMyWishlistTool.TheName)]
    [InlineData(SubmitProductReviewTool.TheName)]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Arrange
        await using var session = _store.CreateSession();

        // Act
        var result = await InvokeAsync(toolName, Build(session, signedIn: false), Arguments(toolName));

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
        Assert.Empty(_wishlists);
    }

    [Fact]
    public async Task SubmitProductReview_NeedsSubmitReviews()
    {
        // Arrange
        await using var session = _store.CreateSession();
        var services = Build(session, authorize: (asked, _) => asked.Name != ReviewsPermissions.SubmitReviews.Name);

        // Act
        var result = await InvokeAsync(SubmitProductReviewTool.TheName, services, Arguments(SubmitProductReviewTool.TheName));

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
        Assert.Equal(ReviewsPermissions.SubmitReviews.Name, Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks).Permission);
    }

    [Fact]
    public async Task UpdateMyWishlist_SavesAProductForSale_ToTheCallersOwnWishlist_AndTakesItOff()
    {
        // Arrange
        await using var session = _store.CreateSession();
        var services = Build(session);

        // Act
        var added = await InvokeAsync(UpdateMyWishlistTool.TheName, services, new() { ["action"] = "add", ["productId"] = "mug" });
        var notAProduct = await InvokeAsync(UpdateMyWishlistTool.TheName, services, new() { ["action"] = "add", ["productId"] = "page" });
        var listed = await InvokeAsync(ListMyWishlistTool.TheName, services, []);
        var removed = await InvokeAsync(UpdateMyWishlistTool.TheName, services, new() { ["action"] = "remove", ["productId"] = "mug" });
        var notSaved = await InvokeAsync(UpdateMyWishlistTool.TheName, services, new() { ["action"] = "remove", ["productId"] = "cap" });

        // Assert
        var item = Assert.Single(AgentToolTestContext.ReadJson(listed).GetProperty("items").EnumerateArray());

        Assert.True(AgentToolTestContext.ReadJson(added).GetProperty("saved").GetBoolean());
        Assert.Equal("Nothing was saved: no product for sale has the id 'page'.", notAProduct);
        Assert.Equal("mug", item.GetProperty("productId").GetString());
        Assert.Equal(12.5m, item.GetProperty("price").GetDecimal());
        Assert.Equal("lowStock", item.GetProperty("stock").GetString());
        Assert.False(AgentToolTestContext.ReadJson(removed).GetProperty("saved").GetBoolean());
        Assert.Empty(_wishlists[AgentToolTestContext.UserId].Items);
        Assert.StartsWith("Nothing was changed: your wishlist has no product with the id 'cap'.", notSaved, StringComparison.Ordinal);
        Assert.Single(_wishlists);
    }

    [Fact]
    public async Task SubmitProductReview_PostsTheBuyersReview_OfAProductTheyBought_Only()
    {
        // Arrange
        await using var session = _store.CreateSession();
        var services = Build(session);

        // Act
        var result = await InvokeAsync(SubmitProductReviewTool.TheName, services, new() { ["productId"] = "mug", ["rating"] = 5, ["title"] = "Great", ["text"] = "Holds a lot of coffee." });
        var notBought = await InvokeAsync(SubmitProductReviewTool.TheName, services, new() { ["productId"] = "cap", ["rating"] = 4 });
        var badRating = await InvokeAsync(SubmitProductReviewTool.TheName, services, new() { ["productId"] = "mug", ["rating"] = 9 });
        var notAProduct = await InvokeAsync(SubmitProductReviewTool.TheName, services, new() { ["productId"] = "page", ["rating"] = 4 });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("pending", json.GetProperty("status").GetString());
        Assert.True(json.GetProperty("verifiedPurchase").GetBoolean());
        Assert.Equal(5, json.GetProperty("rating").GetInt32());
        Assert.Equal("Nothing was posted: only customers who bought Contoso cap can review it.", notBought);
        Assert.StartsWith("Nothing was posted: give how many stars, 1 to", badRating, StringComparison.Ordinal);
        Assert.Equal("Nothing was posted: no product for sale has the id 'page'.", notAProduct);

        await using var check = _store.CreateSession();
        var saved = Assert.Single(await check.Query<ProductReview, ProductReviewIndex>(collection: ReviewsConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken));

        Assert.Equal(AgentToolTestContext.UserId, saved.UserId);
        Assert.Equal("mug", saved.ProductId);
    }

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            UpdateMyWishlistTool.TheName => new() { ["action"] = "add", ["productId"] = "mug" },
            SubmitProductReviewTool.TheName => new() { ["productId"] = "mug", ["rating"] = 5 },
            _ => [],
        };

    private static ContentItem Product(string id, string title)
    {
        var item = new ContentItem { ContentItemId = id, DisplayText = title, ContentType = "Product" };
        item.Weld(new ProductPart { Currency = "USD" });

        return item;
    }

    private ServiceProvider Build(YesSqlSession session, bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var clock = Mock.Of<IClock>(item => item.UtcNow == _now);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => _products.GetValueOrDefault(id));
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((IEnumerable<string> ids, VersionOptions _) => (IEnumerable<ContentItem>)[.. ids.Where(_products.ContainsKey).Select(id => _products[id])]);

        var wishlistStore = new Mock<IWishlistStore>();
        wishlistStore.Setup(store => store.FindByUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => _wishlists.GetValueOrDefault(userId));
        wishlistStore.Setup(store => store.CreateAsync(It.IsAny<Wishlist>(), It.IsAny<CancellationToken>()))
            .Callback((Wishlist wishlist, CancellationToken _) => _wishlists[wishlist.UserId] = wishlist);

        var snapshots = new Mock<IProductSnapshotResolver>();
        snapshots.Setup(resolver => resolver.ResolveAsync(It.IsAny<ProductSnapshotContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductSnapshotContext context, CancellationToken _) => Mock.Of<ISellableProduct>(product => product.UnitPrice == 12.5m && product.Currency == "USD" && product.ContentItemId == context.ContentItem.ContentItemId));

        var stock = new Mock<IProductAvailabilityProvider>();
        stock.Setup(provider => provider.GetAvailabilityAsync(It.IsAny<ProductAvailabilityRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductAvailabilityRequest request, CancellationToken _) => request.Products.ToDictionary(key => key, _ => new ProductAvailability(2, false, 5)));

        var site = new Mock<ISite>();
        site.Setup(item => item.GetOrCreate<ReviewSettings>()).Returns(() => _reviewSettings);
        var siteService = new Mock<ISiteService>();
        siteService.Setup(item => item.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        services.AddSingleton(clock);
        services.AddSingleton(contentManager.Object);
        services.AddSingleton(new WishlistService(wishlistStore.Object, clock));
        services.AddSingleton(snapshots.Object);
        services.AddSingleton(stock.Object);
        services.AddSingleton(session);
        services.AddSingleton(new ReviewService(session, _orders, siteService.Object, [], clock));

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            ListMyWishlistTool.TheName => new ListMyWishlistTool(),
            UpdateMyWishlistTool.TheName => new UpdateMyWishlistTool(),
            _ => new SubmitProductReviewTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
