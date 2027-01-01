using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Services;
using CrestApps.OrchardCore.Tests.Utilities;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Products;

/// <summary>
/// The product search on a real PostgreSQL. Every storefront page searches the product types it lists, and that list
/// alone made PostgreSQL refuse the statement, so the home page of a new store answered 500.
/// </summary>
public sealed class SqlProductSearchServicePostgreSqlTests
{
    private const string Skip = PostgreSqlTestSchema.Missing;

    /// <summary>
    /// Gets whether a PostgreSQL server is given.
    /// </summary>
    public static bool IsPostgreSqlAvailable => PostgreSqlTestSchema.IsAvailable;

    [Fact(Skip = Skip, SkipUnless = nameof(IsPostgreSqlAvailable))]
    public async Task ContentTypesFiltersAndFacets_OnPostgreSql_FindAndCountTheProducts()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var schema = await PostgreSqlTestSchema.CreateAsync();
        using var store = StoreFactory.Create(schema.Use);
        await SqlProductSearchServiceTests.InitializeStoreAsync(store, cancellationToken);
        await using var session = store.CreateSession();
        var service = new SqlProductSearchService(session);

        // Act
        var apparel = await service.SearchAsync(new ProductSearchQuery { ContentTypes = ["Apparel"], Take = 50 }, cancellationToken);
        var filtered = await service.SearchAsync(new ProductSearchQuery
        {
            ContentTypes = ["Apparel", "Footwear"],
            Take = 50,
            Keyword = "o",
            ExcludedContentItemIds = ["p5"],
            Filters =
            [
                new ProductSearchFilter { FacetKey = "color", AttributeKey = "Color", Values = ["Navy", "White"] },
                new ProductSearchFilter { FacetKey = "price", AttributeKey = ProductAttributeKeys.Price, Min = 20m, Max = 80m },
            ],
            Facets =
            [
                new ProductFacetRequest { Key = "color", AttributeKey = "Color" },
                new ProductFacetRequest { Key = "price", AttributeKey = ProductAttributeKeys.Price, IsRange = true },
            ],
            Sort = new ProductListingSort { AttributeKey = ProductAttributeKeys.Price },
        }, cancellationToken);
        var manyExcluded = await service.SearchAsync(new ProductSearchQuery
        {
            ContentTypes = ["Apparel", "Footwear"],
            Take = 50,
            ExcludedContentItemIds = [.. Enumerable.Range(0, SqlProductSearchService.MaxExcludedParameters).Select(index => $"hidden{index}"), "p1"],
        }, cancellationToken);

        // Assert
        Assert.Equal(["p3", "p2", "p1"], apparel.ContentItemIds);
        Assert.Equal(3, apparel.Total);
        Assert.Equal(["p2", "p3", "p4"], filtered.ContentItemIds);
        Assert.Equal(2, filtered.Facets["color"].Values.Single(value => value.Value == "Navy").Count);
        Assert.Equal(22m, filtered.Facets["price"].Min);
        Assert.Equal(75m, filtered.Facets["price"].Max);
        Assert.Equal(5, manyExcluded.Total);
    }
}
