using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Classifieds;
using CrestApps.OrchardCore.Classifieds.AI;
using CrestApps.OrchardCore.Classifieds.Indexes;
using CrestApps.OrchardCore.Classifieds.Models;
using CrestApps.OrchardCore.Classifieds.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Users.Services;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;
using IStore = YesSql.IStore;
using StoreFactory = YesSql.StoreFactory;

namespace CrestApps.OrchardCore.Tests.Classifieds.AI;

/// <summary>
/// The listing tools of the follow-up to PR 1334 (issue #1412, M7 and M8): a poster reaches only their own listings, as
/// their My listings page does, renews one for another term, changes its place (which sends it back for approval when
/// its type needs one), and puts only a store upgrade in their cart; any visitor searches the shown listings, never
/// seeing who posted them.
/// </summary>
public sealed class MyClassifiedsToolTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"classified-tools-{Guid.NewGuid():N}.db");
    private readonly Dictionary<string, ContentItem> _items = new(StringComparer.Ordinal);
    private readonly List<(string ProductId, IReadOnlyDictionary<string, string> Details)> _cart = [];
    private readonly List<string> _actions = [];
    private readonly List<ISession> _sessions = [];
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new ContentItemIndexProvider(), new ClassifiedIndexProvider()]);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            await schemaBuilder.CreateMapIndexTableAsync<ContentItemIndex>(table => table
                .Column<string>("ContentItemId", column => column.WithLength(26))
                .Column<string>("ContentItemVersionId", column => column.WithLength(26))
                .Column<bool>("Published")
                .Column<bool>("Latest")
                .Column<string>("ContentType", column => column.WithLength(255))
                .Column<DateTime>("ModifiedUtc")
                .Column<DateTime>("PublishedUtc")
                .Column<DateTime>("CreatedUtc")
                .Column<string>("Owner", column => column.WithLength(255))
                .Column<string>("Author", column => column.WithLength(255))
                .Column<string>("DisplayText", column => column.WithLength(255)));

            await schemaBuilder.CreateMapIndexTableAsync<ClassifiedIndex>(table => table
                .Column<string>("ContentItemId", column => column.WithLength(26))
                .Column<string>("ContentType", column => column.WithLength(255))
                .Column<string>("Owner", column => column.Nullable().WithLength(255))
                .Column<string>("DisplayText", column => column.Nullable().WithLength(255))
                .Column<int>("Status")
                .Column<DateTime>("ExpiresUtc", column => column.Nullable())
                .Column<DateTime>("FeaturedUntilUtc", column => column.Nullable())
                .Column<DateTime>("SortUtc", column => column.Nullable())
                .Column<double>("Latitude", column => column.Nullable())
                .Column<double>("Longitude", column => column.Nullable())
                .Column<bool>("Published")
                .Column<bool>("Latest"));

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        Add(Listing("bike", "Red bike", AgentToolTestContext.UserId, ClassifiedStatus.Approved, published: true, part =>
        {
            part.Place = "Denver";
            part.Latitude = 39.7392;
            part.Longitude = -104.9903;
            part.ExpiresUtc = _now.AddDays(10);
            part.PostedUtc = _now.AddDays(-20);
        }));
        Add(Listing("sofa", "Old sofa", AgentToolTestContext.UserId, ClassifiedStatus.Expired, published: false, part => part.ExpiresUtc = _now.AddDays(-2)));
        Add(Listing("lamp", "Desk lamp", AgentToolTestContext.UserId, ClassifiedStatus.Rejected, published: false, part => part.RejectReason = "Blurry photo"));
        Add(Listing("car", "Blue car", "u-olga", ClassifiedStatus.Approved, published: true, part =>
        {
            part.Place = "Boulder";
            part.Latitude = 40.015;
            part.Longitude = -105.2705;
            part.PostedUtc = _now.AddDays(-1);
        }));

        var feature = new ContentItem { ContentItemId = "feature-week", ContentItemVersionId = "feature-week-v1", ContentType = "ListingUpgrade", DisplayText = "Feature for a week", Published = true, Latest = true, CreatedUtc = _now };
        feature.Weld(new ClassifiedUpgradePart { Kind = ClassifiedUpgradeKind.Feature, Days = 7 });
        Add(feature);
        Add(new ContentItem { ContentItemId = "mug", ContentItemVersionId = "mug-v1", ContentType = "Product", DisplayText = "Mug", Published = true, Latest = true, CreatedUtc = _now });

        await using (var session = _store.CreateSession())
        {
            foreach (var item in _items.Values)
            {
                await session.SaveAsync(item, cancellationToken: TestContext.Current.CancellationToken);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }

    [Fact]
    public async Task ListMyClassifieds_ListsTheCallersOwnListings_AndTheStoresUpgrades()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListMyClassifiedsTool(), Build(), new());

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var ids = json.GetProperty("listings").EnumerateArray().Select(item => item.GetProperty("listingId").GetString()).Order().ToList();
        var lamp = json.GetProperty("listings").EnumerateArray().Single(item => item.GetProperty("listingId").GetString() == "lamp");

        Assert.Equal(["bike", "lamp", "sofa"], ids);
        Assert.Equal("Blurry photo", lamp.GetProperty("rejectReason").GetString());
        Assert.Equal("feature-week", Assert.Single(json.GetProperty("upgrades").EnumerateArray()).GetProperty("upgradeId").GetString());
        Assert.DoesNotContain("Blue car", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MyClassifiedsTools_RefuseSomeoneNotSignedIn_AndAnswerAnotherPostersListingAsNotFound()
    {
        // Act
        var anonymous = await AgentToolTestContext.InvokeAsync(new ListMyClassifiedsTool(), Build(signedIn: false), new());
        var renewOthers = await AgentToolTestContext.InvokeAsync(new RenewMyClassifiedTool(), Build(), new() { ["listingId"] = "car" });
        var saveOthers = await AgentToolTestContext.InvokeAsync(new SaveMyClassifiedTool(), Build(), new() { ["listingId"] = "car", ["place"] = "Here" });
        var upgradeOthers = await AgentToolTestContext.InvokeAsync(new UpgradeMyClassifiedTool(), Build(), new() { ["listingId"] = "car", ["upgradeId"] = "feature-week" });

        // Assert
        Assert.Equal(ClassifiedsAIToolBase.NotAllowedMessage, anonymous);
        Assert.StartsWith("Nothing was done: you have no listing with the id 'car'.", renewOthers, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was done: you have no listing with the id 'car'.", saveOthers, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was done: you have no listing with the id 'car'.", upgradeOthers, StringComparison.Ordinal);
        Assert.Equal("Boulder", _items["car"].Get<ClassifiedPart>(nameof(ClassifiedPart)).Place);
        Assert.Empty(_cart);
        Assert.Empty(_actions);
    }

    [Fact]
    public async Task RenewMyClassified_RunsAnExpiredListingForAnotherTerm_AndRefusesARejectedOne()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new RenewMyClassifiedTool(), Build(), new() { ["listingId"] = "sofa" }));
        var rejected = await AgentToolTestContext.InvokeAsync(new RenewMyClassifiedTool(), Build(), new() { ["listingId"] = "lamp" });

        // Assert
        var sofa = _items["sofa"].Get<ClassifiedPart>(nameof(ClassifiedPart));

        Assert.Equal("approved", json.GetProperty("listing").GetProperty("status").GetString());
        Assert.Equal(ClassifiedStatus.Approved, sofa.Status);
        Assert.Equal(_now.AddDays(30), sofa.ExpiresUtc);
        Assert.Contains("publish:sofa", _actions);
        Assert.StartsWith("Nothing was renewed: only a listing that's up or expired can be renewed.", rejected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveMyClassified_ChangesThePlace_AndSendsTheListingBackForApproval()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveMyClassifiedTool(), Build(), new() { ["listingId"] = "bike", ["place"] = "Aurora", ["latitude"] = 39.7294, ["longitude"] = -104.8319 }));
        var half = await AgentToolTestContext.InvokeAsync(new SaveMyClassifiedTool(), Build(), new() { ["listingId"] = "sofa", ["latitude"] = 39.7 });

        // Assert
        var bike = _items["bike"].Get<ClassifiedPart>(nameof(ClassifiedPart));

        Assert.Equal("Aurora", bike.Place);
        Assert.Equal(39.7294, bike.Latitude);
        Assert.Equal(ClassifiedStatus.Pending, bike.Status);
        Assert.Contains("unpublish:bike", _actions);
        Assert.Contains("taken down until a moderator approves it again", json.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed: enter both a latitude", half, StringComparison.Ordinal);
        Assert.Null(_items["sofa"].Get<ClassifiedPart>(nameof(ClassifiedPart)).Latitude);
    }

    [Fact]
    public async Task UpgradeMyClassified_PutsOnlyAStoreUpgradeInTheCart_ForTheListing()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new UpgradeMyClassifiedTool(), Build(), new() { ["listingId"] = "bike", ["upgradeId"] = "feature-week" }));
        var notAnUpgrade = await AgentToolTestContext.InvokeAsync(new UpgradeMyClassifiedTool(), Build(), new() { ["listingId"] = "bike", ["upgradeId"] = "mug" });

        // Assert
        var (productId, details) = Assert.Single(_cart);

        Assert.Equal("feature-week", productId);
        Assert.Equal("bike", details[ClassifiedsConstants.ListingDetail]);
        Assert.Equal("Feature for a week", json.GetProperty("upgrade").GetString());
        Assert.StartsWith("Nothing was added: 'mug' is not one of the store's listing upgrades.", notAnUpgrade, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchClassifieds_FindsShownListingsNearAPlace_ForAGuest_WithoutWhoPostedThem()
    {
        // Act
        var all = await AgentToolTestContext.InvokeAsync(new SearchClassifiedsTool(), Build(signedIn: false), new());
        var near = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SearchClassifiedsTool(), Build(signedIn: false), new() { ["latitude"] = 39.74, ["longitude"] = -104.99, ["kilometers"] = 5 }));
        var half = await AgentToolTestContext.InvokeAsync(new SearchClassifiedsTool(), Build(signedIn: false), new() { ["latitude"] = 39.74 });

        // Assert
        var ids = AgentToolTestContext.ReadJson(all).GetProperty("listings").EnumerateArray().Select(item => item.GetProperty("listingId").GetString()).Order().ToList();

        Assert.Equal(["bike", "car"], ids);
        Assert.DoesNotContain(AgentToolTestContext.UserId, all, StringComparison.Ordinal);
        Assert.DoesNotContain("u-olga", all, StringComparison.Ordinal);
        Assert.Equal("bike", Assert.Single(near.GetProperty("listings").EnumerateArray()).GetProperty("listingId").GetString());
        Assert.StartsWith("Nothing was searched: give both a latitude", half, StringComparison.Ordinal);
    }

    private void Add(ContentItem item)
        => _items[item.ContentItemId] = item;

    private static ContentItem Listing(string id, string title, string owner, ClassifiedStatus status, bool published, Action<ClassifiedPart> configure)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = "Listing",
            DisplayText = title,
            Owner = owner,
            Published = published,
            Latest = true,
            CreatedUtc = _now.AddDays(-30),
        };
        var part = new ClassifiedPart { Status = status };

        configure(part);
        item.Weld(part);

        return item;
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions options) => _items.TryGetValue(id, out var item) && (!options.IsPublished || item.Published) ? item : null);
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Callback((ContentItem item) => _actions.Add("update:" + item.ContentItemId)).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).Callback((ContentItem item) => _actions.Add("publish:" + item.ContentItemId)).ReturnsAsync(true);
        contentManager.Setup(manager => manager.UnpublishAsync(It.IsAny<ContentItem>())).Callback((ContentItem item) => _actions.Add("unpublish:" + item.ContentItemId)).ReturnsAsync(true);
        contentManager.Setup(manager => manager.PopulateAspectAsync(It.IsAny<ContentItem>(), It.IsAny<ContentItemMetadata>()))
            .ReturnsAsync((IContent _, ContentItemMetadata metadata) => metadata);
        services.AddSingleton(contentManager.Object);

        var listingType = Definition("Listing", nameof(ClassifiedPart));
        var upgradeType = Definition("ListingUpgrade", nameof(ClassifiedUpgradePart));
        var productType = Definition("Product");
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([listingType, upgradeType, productType]);
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => name switch
            {
                "Listing" => listingType,
                "ListingUpgrade" => upgradeType,
                "Product" => productType,
                _ => null,
            });

        var session = _store.CreateSession();
        _sessions.Add(session);
        services.AddSingleton<ISession>(session);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);
        services.AddSingleton(clock.Object);

        services.AddSingleton(new ClassifiedService(
            contentManager.Object,
            definitions.Object,
            session,
            Mock.Of<ICommerceEmailSender>(),
            clock.Object,
            new PassThroughStringLocalizer<ClassifiedService>(),
            Mock.Of<IUserService>(),
            Mock.Of<ISiteService>()));

        var carts = new Mock<ICartService>();
        carts.Setup(service => service.AddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .Callback((string productId, string _, string _, int _, IReadOnlyDictionary<string, string> _, IReadOnlyDictionary<string, string> details, CancellationToken _) => _cart.Add((productId, details)))
            .ReturnsAsync(new CartResult { Succeeded = true });
        services.AddSingleton(carts.Object);

        return services.BuildServiceProvider();
    }

    private static ContentTypeDefinition Definition(string name, params string[] parts)
        => new(
            name,
            name,
            parts.Select(part => new ContentTypePartDefinition(part, new ContentPartDefinition(part, [], new JsonObject()), new JsonObject())),
            new JsonObject());
}
