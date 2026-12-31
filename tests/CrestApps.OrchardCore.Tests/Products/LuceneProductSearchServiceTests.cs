using System.Globalization;
using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Core.Search;
using CrestApps.OrchardCore.Products.Lucene.Services;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Moq;
using OrchardCore.Indexing.Models;
using OrchardCore.Lucene.Core;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Products;

/// <summary>
/// Runs the product search against a real Lucene index held in memory, with the fields a product search index has.
/// </summary>
public sealed class LuceneProductSearchServiceTests : IDisposable
{
    private const string Color = "Color";

    private readonly RAMDirectory _directory = new();

    public void Dispose()
        => _directory.Dispose();

    [Fact]
    public async Task ExcludedProducts_AreLeftOutOfThePage_TheTotal_AndEveryFacet()
    {
        // Arrange
        Index([Product("p1", 10m, "Black"), Product("p2", 20m, "Black"), Product("p3", 30m, "Navy"), Product("p4", 40m, "Tan")]);

        // Act
        var result = await SearchAsync(query =>
        {
            query.ExcludedContentItemIds = ["p1", "p4", "not-a-product"];
            query.Take = 1;
        });

        // Assert
        Assert.Equal(["p2"], result.ContentItemIds);
        Assert.Equal(2, result.Total);
        Assert.Equal(new Dictionary<string, int> { ["Black"] = 1, ["Navy"] = 1 }, Colors(result));
        Assert.Equal(20m, result.Facets["price"].Min);
        Assert.Equal(30m, result.Facets["price"].Max);
    }

    [Fact]
    public async Task ExcludedProducts_AreLeftOut_WhenNothingElseNarrowsTheSearch()
    {
        // Arrange
        Index([Product("p1", 10m, "Black"), Product("p2", 20m, "Navy")]);

        // Act
        var result = await SearchAsync(query =>
        {
            query.ContentTypes = [];
            query.ExcludedContentItemIds = ["p1"];
        });

        // Assert
        Assert.Equal(["p2"], result.ContentItemIds);
        Assert.Equal(1, result.Total);
    }

    [Fact]
    public async Task ThousandsOfExcludedProducts_AreLeftOut()
    {
        // Arrange: more than the clauses a boolean query of Lucene takes (1,024).
        var hidden = Enumerable.Range(0, 3_200).Select(index => $"hidden{index:D6}").ToArray();
        Index([Product("p1", 10m, "Black"), .. hidden.Select(id => Product(id, 500m, "Purple")), Product("p2", 20m, "Navy")]);

        // Act
        var everything = await SearchAsync(_ => { });
        var result = await SearchAsync(query => query.ExcludedContentItemIds = hidden);

        // Assert
        Assert.Equal(3_202, everything.Total);
        Assert.Equal(["p1", "p2"], result.ContentItemIds);
        Assert.Equal(2, result.Total);
        Assert.Equal(new Dictionary<string, int> { ["Black"] = 1, ["Navy"] = 1 }, Colors(result));
        Assert.Equal(20m, result.Facets["price"].Max);
    }

    private static Dictionary<string, int> Colors(ProductSearchResult result)
        => result.Facets["color"].Values.ToDictionary(value => value.Value, value => value.Count);

    private static ProductSearchDocument Product(string id, decimal price, string color)
        => new()
        {
            ContentItemId = id,
            ContentType = "Apparel",
            Title = id,
            Price = price,
            PublishedUtc = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
            Attributes =
            [
                new ProductAttributeValue { Key = ProductAttributeKeys.Price, Number = price },
                new ProductAttributeValue { Key = Color, Text = color, Label = color },
            ],
        };

    // Keywords as one term, numbers as doubles and texts analyzed, the way Orchard Core's Lucene module writes them.
    private void Index(IEnumerable<ProductSearchDocument> products)
    {
        using var analyzer = new StandardAnalyzer(LuceneVersion.LUCENE_48);
        using var writer = new IndexWriter(_directory, new IndexWriterConfig(LuceneVersion.LUCENE_48, analyzer));

        foreach (var product in products)
        {
            var document = new Document();

            foreach (var field in ProductSearchIndexFields.GetFields(product))
            {
                foreach (var value in field.Values)
                {
                    document.Add(field.Kind switch
                    {
                        ProductIndexFieldKind.Number => new DoubleField(field.Name, Convert.ToDouble(value, CultureInfo.InvariantCulture), Field.Store.YES),
                        ProductIndexFieldKind.Text => new TextField(field.Name, (string)value, Field.Store.YES),
                        ProductIndexFieldKind.Date => new StringField(field.Name, DateTools.DateToString((DateTime)value, DateResolution.SECOND), Field.Store.YES),
                        _ => new StringField(field.Name, (string)value, Field.Store.YES),
                    });
                }
            }

            writer.AddDocument(document);
        }
    }

    private async Task<ProductSearchResult> SearchAsync(Action<ProductSearchQuery> configure)
    {
        var query = new ProductSearchQuery
        {
            ContentTypes = ["Apparel"],
            Sort = new ProductListingSort { Key = "price-asc", AttributeKey = ProductAttributeKeys.Price },
            Facets =
            [
                new ProductFacetRequest { Key = "color", AttributeKey = Color },
                new ProductFacetRequest { Key = "price", AttributeKey = ProductAttributeKeys.Price, IsRange = true },
            ],
        };
        configure(query);

        using var reader = DirectoryReader.Open(_directory);
        var store = new Mock<ILuceneIndexStore>();
        store.Setup(candidate => candidate.SearchAsync(It.IsAny<IndexProfile>(), It.IsAny<Func<IndexSearcher, Task>>()))
            .Returns((IndexProfile _, Func<IndexSearcher, Task> search) => search(new IndexSearcher(reader)));

        return await new LuceneProductSearchService(store.Object).SearchAsync(new IndexProfile { IndexName = "products" }, query, TestContext.Current.CancellationToken);
    }
}
