using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Products.Core.Feeds;
using CrestApps.OrchardCore.Products.Core.Listing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// The catalog agents read, and the store's AI tools over it, hold the products their reader may open.
/// </summary>
public sealed class UcpCatalogTests
{
    private const string Open = "open-1";
    private const string MembersOnly = "members-1";

    private static readonly ClaimsPrincipal _member = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "mia"), new Claim(ClaimTypes.Role, "Member")], "Test"));

    private readonly List<ProductSearchQuery> _queries = [];
    private readonly List<ClaimsPrincipal> _readers = [];
    private readonly Mock<IContentListRestriction> _restriction = new();
    private readonly UcpCatalog _catalog;

    public UcpCatalogTests()
    {
        _restriction
            .Setup(restriction => restriction.GetHiddenIdsAsync(It.Is<IReadOnlyCollection<string>>(types => types.Single() == "Lamp"), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyCollection<string> _, ClaimsPrincipal reader, CancellationToken _) => _readers.Add(reader))
            .ReturnsAsync((IReadOnlyCollection<string> _, ClaimsPrincipal reader, CancellationToken _) => reader?.IsInRole("Member") == true ? [] : [MembersOnly]);

        var search = new Mock<IProductSearchService>();
        search
            .Setup(service => service.SearchAsync(It.IsAny<ProductSearchQuery>(), It.IsAny<CancellationToken>()))
            .Callback((ProductSearchQuery query, CancellationToken _) => _queries.Add(query))
            .ReturnsAsync((ProductSearchQuery query, CancellationToken _) =>
            {
                var found = new[] { MembersOnly, Open }.Except(query.ExcludedContentItemIds ?? []).ToArray();

                return new ProductSearchResult { ContentItemIds = found, Total = found.Length };
            });

        var feeds = new Mock<IProductFeedService>();
        // Finds a product however its id is written, as a database that ignores case does.
        feeds
            .Setup(service => service.BuildAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, string _, bool _, CancellationToken _) =>
                new ProductFeed([.. ids.Select(id => id.Trim().ToLowerInvariant()).Select(id => new ProductFeedItem { Id = id, ContentItemId = id, Title = id, Currency = "USD", Price = 10m, ShowToAgents = true })], [], DateTime.UnixEpoch));

        var definitions = new Mock<IContentDefinitionManager>();
        definitions
            .Setup(manager => manager.ListTypeDefinitionsAsync())
            .ReturnsAsync([new ContentTypeDefinitionBuilder().WithName("Lamp").WithPart("ProductPart", new ContentPartDefinition("ProductPart"), _ => { }).Build(), new ContentTypeDefinitionBuilder().WithName("Page").Build()]);

        _catalog = new UcpCatalog(search.Object, feeds.Object, definitions.Object, [_restriction.Object]);
    }

    [Fact]
    public async Task ASearch_LeavesOutTheProductsItsReaderMayNotOpen_InOneQuery()
    {
        // Act
        var (products, total) = await _catalog.SearchAsync(null, 0, 20, null, reader: null, TestContext.Current.CancellationToken);
        var (membersProducts, membersTotal) = await _catalog.SearchAsync(null, 0, 20, null, _member, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([Open], Ids(products));
        Assert.Equal(1, total);
        Assert.Equal([MembersOnly, Open], Ids(membersProducts));
        Assert.Equal(2, membersTotal);
        Assert.Equal([MembersOnly], _queries[0].ExcludedContentItemIds);
        Assert.Equal([null, _member], _readers);
    }

    [Fact]
    public async Task ALookup_LeavesOutTheProductsItsReaderMayNotOpen()
    {
        // Act
        var products = await _catalog.WriteAsync([MembersOnly, Open], null, reader: null, TestContext.Current.CancellationToken);
        var membersProducts = await _catalog.WriteAsync([MembersOnly, Open], null, _member, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([Open], Ids(products));
        Assert.Equal([MembersOnly, Open], Ids(membersProducts));
    }

    [Theory]
    [InlineData("MEMBERS-1")]
    [InlineData("members-1 ")]
    public async Task ALookup_ChecksTheProductsItFound_HoweverTheirIdsAreWritten(string id)
    {
        // Act
        var products = await _catalog.WriteAsync([id], null, reader: null, TestContext.Current.CancellationToken);
        var membersProducts = await _catalog.WriteAsync([id], null, _member, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(products);
        Assert.Equal([MembersOnly], Ids(membersProducts));
    }

    [Fact]
    public async Task WhenARestrictionCantBeRead_NothingIsSearched()
    {
        // Arrange
        _restriction
            .Setup(restriction => restriction.GetHiddenIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => _catalog.SearchAsync(null, 0, 20, null, reader: null, TestContext.Current.CancellationToken));
        Assert.Empty(_queries);
    }

    [Fact]
    public async Task TheStoreTools_ReadTheCatalogAsTheirCaller()
    {
        // Act
        var visitorsSearch = JsonNode.Parse(await InvokeAsync(new SearchStoreProductsTool(), new ClaimsPrincipal(new ClaimsIdentity())));
        var membersSearch = JsonNode.Parse(await InvokeAsync(new SearchStoreProductsTool(), _member));
        var visitorsProduct = await InvokeAsync(new GetStoreProductTool(), new ClaimsPrincipal(new ClaimsIdentity()), MembersOnly);
        var membersProduct = await InvokeAsync(new GetStoreProductTool(), _member, MembersOnly);

        // Assert
        Assert.Equal([Open], Ids(visitorsSearch["products"].AsArray()));
        Assert.Equal([MembersOnly, Open], Ids(membersSearch["products"].AsArray()));
        Assert.Equal("There is no such product.", visitorsProduct);
        Assert.Equal(MembersOnly, JsonNode.Parse(membersProduct)["id"].GetValue<string>());
    }

    [Fact]
    public async Task TheStoreTools_ReadTheCatalogAsAVisitor_ForAKeyThatStandsForNoOne()
    {
        // Arrange
        var key = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "1", Kind = AIApiKeyKind.Browser }, []);

        // Act
        await InvokeAsync(new SearchStoreProductsTool(), key);
        await InvokeAsync(new GetStoreProductTool(), key, Open);

        // Assert
        Assert.Equal(2, _readers.Count);
        Assert.All(_readers, reader => Assert.NotEqual(true, reader?.Identity?.IsAuthenticated));
    }

    private async Task<string> InvokeAsync(AIFunction tool, ClaimsPrincipal caller, string id = null)
    {
        var services = new ServiceCollection()
            .AddSingleton(_catalog)
            .AddSingleton(Mock.Of<IAgentItemResolver>())
            .AddSingleton(Mock.Of<IUserAccessor>(accessor => accessor.User == caller))
            .BuildServiceProvider();

        return (await tool.InvokeAsync(new AIFunctionArguments(id is null ? [] : new Dictionary<string, object> { ["id"] = id }) { Services = services }, TestContext.Current.CancellationToken))?.ToString();
    }

    private static string[] Ids(JsonArray products)
        => [.. products.Select(product => product["id"].GetValue<string>())];
}
