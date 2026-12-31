using System.Security.Claims;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Services;
using Moq;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Products;

/// <summary>
/// A listing page searches without the products its visitor may not open, so its pages, total and filters are those of
/// the products it shows.
/// </summary>
public sealed class ProductListingSearchTests
{
    private static readonly ClaimsPrincipal _visitor = new(new ClaimsIdentity());

    [Fact]
    public async Task TheProductsEveryRestrictionHides_AreLeftOutOfTheSearch_AlwaysInTheSameOrder()
    {
        // Arrange
        ProductSearchQuery searched = null;
        var service = SearchService(query => searched = query, _ => new ProductSearchResult { Total = 1, ContentItemIds = ["open"] });
        var first = Restriction(["b", "a"]);
        var second = Restriction(["c", "b"]);

        // Act
        var result = await new ProductListingSearch(service.Object, [first.Object, second.Object])
            .SearchAsync(new ProductSearchQuery { ContentTypes = ["Book", "Course"] }, _visitor, TestContext.Current.CancellationToken);

        // Assert: asked once each, for the types the page lists.
        Assert.Equal(["a", "b", "c"], searched.ExcludedContentItemIds);
        Assert.Equal(["open"], result.ContentItemIds);
        first.Verify(restriction => restriction.GetHiddenIdsAsync(new[] { "Book", "Course" }, _visitor, It.IsAny<CancellationToken>()), Times.Once);
        second.Verify(restriction => restriction.GetHiddenIdsAsync(new[] { "Book", "Course" }, _visitor, It.IsAny<CancellationToken>()), Times.Once);
        service.Verify(search => search.SearchAsync(It.IsAny<ProductSearchQuery>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WithNoRestriction_NothingIsLeftOut()
    {
        // Arrange
        ProductSearchQuery searched = null;
        var service = SearchService(query => searched = query, _ => new ProductSearchResult());

        // Act
        await new ProductListingSearch(service.Object, []).SearchAsync(new ProductSearchQuery(), _visitor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(searched.ExcludedContentItemIds);
    }

    [Fact]
    public async Task WhenTheHiddenProductsCantBeRead_ThePageFails_AndNothingIsSearched()
    {
        // Arrange
        var service = SearchService(_ => { }, _ => new ProductSearchResult { Total = 30 });
        var restriction = new Mock<IContentListRestriction>();
        restriction.Setup(candidate => candidate.GetHiddenIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException());

        // Act
        await Assert.ThrowsAsync<TimeoutException>(() => new ProductListingSearch(service.Object, [Restriction(["a"]).Object, restriction.Object])
            .SearchAsync(new ProductSearchQuery(), _visitor, TestContext.Current.CancellationToken));

        // Assert
        service.Verify(search => search.SearchAsync(It.IsAny<ProductSearchQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(22, 24, 12)]
    [InlineData(22, 1200, 12)]
    [InlineData(24, 24, 12)]
    [InlineData(5, 12, 0)]
    public async Task APagePastTheLastOne_ShowsTheLastPage(int total, int skip, int expectedSkip)
    {
        // Arrange: a bookmark, or the address a member left on screen when they signed out.
        var skips = new List<int>();
        var service = SearchService(
            query => skips.Add(query.Skip),
            query => new ProductSearchResult { Total = total, ContentItemIds = query.Skip < total ? ["shown"] : [] });

        // Act
        var result = await new ProductListingSearch(service.Object, [])
            .SearchAsync(new ProductSearchQuery { Skip = skip, Take = 12 }, _visitor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([skip, expectedSkip], skips);
        Assert.Equal(["shown"], result.ContentItemIds);
    }

    [Fact]
    public async Task ALastPageThatIsGoneToo_IsWorkedOutAgain()
    {
        // Arrange: the page asked for was cached when there were 30 products, the next one is read when 10 are left.
        var service = SearchService(
            _ => { },
            query => query.Skip switch
            {
                36 => new ProductSearchResult { Total = 30 },
                24 => new ProductSearchResult { Total = 10 },
                _ => new ProductSearchResult { Total = 10, ContentItemIds = ["shown"] },
            });
        var query = new ProductSearchQuery { Skip = 36, Take = 12 };

        // Act
        var result = await new ProductListingSearch(service.Object, []).SearchAsync(query, _visitor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["shown"], result.ContentItemIds);
        Assert.Equal(0, query.Skip);
    }

    [Theory]
    [InlineData(0, 24)]
    [InlineData(22, 12)]
    [InlineData(22, 0)]
    public async Task APageThatExists_OrAListingWithNoProducts_IsSearchedOnce(int total, int skip)
    {
        // Arrange
        var service = SearchService(_ => { }, _ => new ProductSearchResult { Total = total });

        // Act
        await new ProductListingSearch(service.Object, [])
            .SearchAsync(new ProductSearchQuery { Skip = skip, Take = 12 }, _visitor, TestContext.Current.CancellationToken);

        // Assert
        service.Verify(search => search.SearchAsync(It.IsAny<ProductSearchQuery>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static Mock<IProductSearchService> SearchService(Action<ProductSearchQuery> searched, Func<ProductSearchQuery, ProductSearchResult> answer)
    {
        var service = new Mock<IProductSearchService>();
        service.Setup(search => search.SearchAsync(It.IsAny<ProductSearchQuery>(), It.IsAny<CancellationToken>()))
            .Callback((ProductSearchQuery query, CancellationToken _) => searched(query))
            .ReturnsAsync((ProductSearchQuery query, CancellationToken _) => answer(query));

        return service;
    }

    private static Mock<IContentListRestriction> Restriction(string[] hidden)
    {
        var restriction = new Mock<IContentListRestriction>();
        restriction.Setup(candidate => candidate.GetHiddenIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(hidden);

        return restriction;
    }
}
