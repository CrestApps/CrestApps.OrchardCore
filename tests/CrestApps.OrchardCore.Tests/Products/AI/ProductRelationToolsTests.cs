using System.Text.Json;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Services;
using CrestApps.OrchardCore.Products.ViewModels;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Tests.Products.AI;

/// <summary>
/// <c>setProductBundleItems</c>, <c>setGroupedProducts</c> and <c>setProductRecommendations</c> (issue #1412, M3) pick other
/// products with their editors' rules (<see cref="ProductBundleRules"/>, <see cref="ProductPickRules"/>), refuse what those
/// editors drop, and save a draft unless asked to publish; the rules classes store what the editors stored before.
/// </summary>
public sealed class ProductRelationToolsTests
{
    [Fact]
    public async Task SetProductBundleItems_SavesTheProductsWithTheirQuantities_MergingTheSameProduct()
    {
        // Arrange
        var harness = Catalog();

        // Act
        var json = CatalogToolHarness.Read(await CatalogProductToolsTests.InvokeAsync(SetProductBundleItemsTool.TheName, harness.Build(), new()
        {
            ["contentItemId"] = "gadget",
            ["items"] = JsonElement.Parse("[{\"contentItemId\":\"mug\",\"quantity\":2},{\"contentItemId\":\"cap\"},{\"contentItemId\":\"mug\",\"quantity\":1}]"),
        }));

        // Assert
        var items = harness.Product.GetOrCreate<ProductBundlePart>().Items;

        Assert.Equal(["mug", "cap"], items.Select(item => item.ContentItemId));
        Assert.Equal([3, 1], items.Select(item => item.Quantity));
        Assert.Equal("Mug", items[0].Title);
        Assert.Equal(["update", "saveDraft"], harness.Actions);
        Assert.Equal(2, json.GetProperty("items").GetArrayLength());
    }

    [Theory]
    [InlineData("[{\"contentItemId\":\"shirt\"}]", "T-shirt is sold in variants")]
    [InlineData("[{\"contentItemId\":\"kit\"}]", "Kit is a bundle itself")]
    [InlineData("[{\"contentItemId\":\"gadget\"}]", "a bundle can't hold itself")]
    [InlineData("[{\"contentItemId\":\"about\"}]", "no product has the content item id 'about'")]
    [InlineData("[{\"contentItemId\":\"mug\",\"quantity\":101}]", "a quantity from 1 to 100")]
    public async Task SetProductBundleItems_RefusesWhatTheBundleEditorRefusesOrDrops(string items, string expected)
    {
        // Arrange
        var harness = Catalog();

        // Act
        var result = await CatalogProductToolsTests.InvokeAsync(SetProductBundleItemsTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["items"] = JsonElement.Parse(items) });

        // Assert
        Assert.Contains(expected, result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductBundleItems_RefusesMoreThanTenProducts()
    {
        // Arrange
        var harness = Catalog();
        var ids = Enumerable.Range(1, 11).Select(index => $"p{index}").ToList();

        foreach (var id in ids)
        {
            harness.Add(id, "Plain", id, new ProductPart { Price = 1m });
        }

        // Act
        var result = await CatalogProductToolsTests.InvokeAsync(SetProductBundleItemsTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["items"] = JsonSerializer.SerializeToElement(ids.Select(id => new { contentItemId = id })) });

        // Assert
        Assert.Contains("at most 10 different products", result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductBundleItems_RefusesACallerWhoMayNotEditTheBundle()
    {
        // Arrange
        var harness = Catalog();

        // Act
        var result = await CatalogProductToolsTests.InvokeAsync(SetProductBundleItemsTool.TheName, harness.Build(authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name), new() { ["contentItemId"] = "gadget", ["items"] = JsonElement.Parse("[]") });

        // Assert
        Assert.Equal(ProductsAIToolBase.NotAllowedMessage, result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetGroupedProducts_SavesTheProducts_AndRefusesItselfOrAnUnknownId()
    {
        // Arrange
        var harness = Catalog();
        var services = harness.Build();

        // Act
        var self = await CatalogProductToolsTests.InvokeAsync(SetGroupedProductsTool.TheName, services, new() { ["contentItemId"] = "gadget", ["productIds"] = new[] { "mug", "gadget" } });
        var unknown = await CatalogProductToolsTests.InvokeAsync(SetGroupedProductsTool.TheName, services, new() { ["contentItemId"] = "gadget", ["productIds"] = new[] { "nope" } });
        var json = CatalogToolHarness.Read(await CatalogProductToolsTests.InvokeAsync(SetGroupedProductsTool.TheName, services, new() { ["contentItemId"] = "gadget", ["productIds"] = new[] { "mug", "cap", "mug" } }));

        // Assert
        Assert.Equal("Nothing was changed: a grouped product can't show itself.", self);
        Assert.Contains("no product has the content item id 'nope'", unknown);
        Assert.Equal(["mug", "cap"], harness.Product.GetOrCreate<ProductGroupPart>().ProductIds);
        Assert.Equal("Cap", json.GetProperty("groupedProducts")[1].GetProperty("title").GetString());
        Assert.Equal(["update", "saveDraft"], harness.Actions);
    }

    [Fact]
    public async Task SetProductRecommendations_ReplacesTheListGiven_AndKeepsTheOther()
    {
        // Arrange
        var harness = Catalog();
        harness.Product.Weld(new ProductRecommendationsPart { UpsellIds = ["cap"], CrossSellIds = ["cap"] });

        // Act
        var json = CatalogToolHarness.Read(await CatalogProductToolsTests.InvokeAsync(SetProductRecommendationsTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["upsellIds"] = new[] { "mug" } }));

        // Assert
        var part = harness.Product.GetOrCreate<ProductRecommendationsPart>();

        Assert.Equal(["mug"], part.UpsellIds);
        Assert.Equal(["cap"], part.CrossSellIds);
        Assert.Equal("Mug", json.GetProperty("upsells")[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task SetProductRecommendations_RefusesMoreThanTwelve()
    {
        // Arrange
        var harness = Catalog();
        var ids = Enumerable.Range(1, 13).Select(index => $"p{index}").ToArray();

        foreach (var id in ids)
        {
            harness.Add(id, "Plain", id, new ProductPart { Price = 1m });
        }

        // Act
        var result = await CatalogProductToolsTests.InvokeAsync(SetProductRecommendationsTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["crossSellIds"] = ids });

        // Assert
        Assert.Contains("at most 12 cross-sells", result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public void ProductBundleRules_StoreTheRowsAsTheBundleEditorDid()
    {
        // Act
        var selection = ProductBundleRules.Select("self", [("a", null), (" b ", 2), ("a", 3), ("self", 1), ("c", 0), (null, 5)]);

        // Assert
        Assert.Equal([("a", 4), ("b", 2)], selection.Items);
        Assert.True(selection.HoldsItself);
        Assert.True(selection.QuantityOutOfRange);
    }

    [Fact]
    public void ProductPartRules_StoreTiersDiscountsAndAddOnsAsTheProductEditorDid()
    {
        // Act
        var tiers = ProductPartRules.NormalizePriceTiers([new() { MinQuantity = 10, PercentOff = 5m }, new() { MinQuantity = 10, PercentOff = 8m }, new() { MinQuantity = 1, PercentOff = 5m }, new()]);
        var roles = ProductPartRules.NormalizeRoleDiscounts([new() { Role = "VIP", PercentOff = 5m }, new() { Role = "vip", PercentOff = 9m }]);
        var addOns = ProductPartRules.NormalizeAddOns([new ProductAddOnViewModel { Label = " Wrap ", Price = 150m, PriceBasis = ProductAddOnPriceBasis.PercentOfPrice }, new ProductAddOnViewModel { Label = " " }], () => "new-id");

        // Assert
        Assert.Equal(8m, Assert.Single(tiers).PercentOff);
        Assert.False(ProductPartRules.ArePriceTiersValid([new() { MinQuantity = 1, PercentOff = 5m }]));
        Assert.True(ProductPartRules.ArePriceTiersValid([new()]));
        Assert.Equal(9m, Assert.Single(roles).PercentOff);
        Assert.Equal(100m, Assert.Single(addOns).Price);
        Assert.Equal("Wrap", addOns[0].Label);
        Assert.Equal("new-id", addOns[0].AddOnId);
        Assert.Equal(ProductQuantityProblem.MostBelowLeast, ProductPartRules.CheckQuantities(5, 2, null));
        Assert.Equal(ProductQuantityProblem.BelowOne, ProductPartRules.CheckQuantities(0, null, null));
        Assert.Null(ProductPartRules.CheckQuantities(null, null, null));
        Assert.False(ProductPartRules.IsExternalUrlValid("javascript:alert(1)"));
        Assert.True(ProductPartRules.IsExternalUrlValid(" "));
    }

    // The Gadget product, two single products, one sold in variants, a bundle, and an item that is not a product.
    private static CatalogToolHarness Catalog()
    {
        var harness = new CatalogToolHarness();
        harness.Add("mug", "Plain", "Mug", new ProductPart { Price = 5m });
        harness.Add("cap", "Plain", "Cap", new ProductPart { Price = 8m });
        harness.Add("shirt", "Plain", "T-shirt", new ProductPart { Price = 20m }).Weld(new ProductVariantsPart
        {
            Options = [new ProductOption { Name = "Size", Values = ["S"] }],
            Variants = [new ProductVariant { VariantId = "v-s", Options = new(StringComparer.OrdinalIgnoreCase) { ["Size"] = "S" } }],
        });
        harness.Add("kit", "Plain", "Kit", new ProductPart { Price = 30m }).Weld(new ProductBundlePart { Items = [new ProductBundleItem { ContentItemId = "mug", Quantity = 1 }] });
        harness.Add("about", "Article", "About us");

        return harness;
    }
}
