using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.AI;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Tests.Products.AI;

/// <summary>
/// The catalog tools of issue #1412 (M3) read a product as its editor shows it and change it with its editors' rules:
/// <c>getProduct</c>, <c>saveProduct</c>, <c>setProductStatus</c>, <c>saveProductPlans</c>, <c>setProductPriceTiers</c> and
/// <c>setProductAddOns</c> need <c>EditContent</c> on the product (publishing <c>PublishContent</c>, deleting
/// <c>DeleteContent</c>), refuse a caller who is not signed in, save a draft unless asked to publish, and save nothing when a
/// value breaks a rule.
/// </summary>
public sealed class CatalogProductToolsTests
{
    public static TheoryData<string> ProductTools => new()
    {
        GetProductTool.TheName,
        SaveProductTool.TheName,
        SetProductStatusTool.TheName,
        SaveProductPlansTool.TheName,
        SetProductPriceTiersTool.TheName,
        SetProductAddOnsTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ProductTools))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var result = await InvokeAsync(toolName, harness.Build(signedIn: false), ArgumentsFor(toolName));

        // Assert
        Assert.Equal(ProductsAIToolBase.NotAllowedMessage, result);
        Assert.Empty(harness.Actions);
    }

    [Theory]
    [MemberData(nameof(ProductTools))]
    public async Task Tool_RefusesACallerWhoMayNotEditOrPublishTheProduct(string toolName)
    {
        // Arrange
        var harness = new CatalogToolHarness();
        var services = harness.Build(authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name && permission.Name != CommonPermissions.PublishContent.Name && permission.Name != CommonPermissions.DeleteContent.Name);

        // Act
        var result = await InvokeAsync(toolName, services, ArgumentsFor(toolName));

        // Assert
        Assert.DoesNotContain("\"contentItemId\"", result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task GetProduct_ReadsTheProductAsItsEditorShowsIt()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Add("mug", "Plain", "Mug", new ProductPart { Price = 5m });
        harness.Product.Alter<ProductPart>(part =>
        {
            part.CompareAtPrice = 12m;
            part.MinQuantity = 2;
            part.PriceTiers = [new ProductPriceTier { MinQuantity = 10, PercentOff = 5m }];
            part.RoleDiscounts = [new ProductRoleDiscount { Role = "Wholesale", PercentOff = 20m }];
            part.AddOns = [new ProductAddOn { AddOnId = "wrap", Label = "Gift wrap", Kind = ProductAddOnKind.Checkbox, Price = 3m }];
        });
        harness.Product.Weld(new ProductPricePart { Prices = [new ProductPrice { PriceId = "monthly", Name = "Monthly", Amount = 9m, Kind = PriceKind.Recurring, BillingDuration = 1, Interval = BillingInterval.Month, EffectiveFromUtc = new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc) }] });
        harness.Product.Weld(new ProductRecommendationsPart { UpsellIds = ["mug"] });
        ((JsonObject)harness.Product.Content)["HtmlBodyPart"] = new JsonObject { ["Html"] = "<p>A gadget.</p>" };
        ((JsonObject)harness.Product.Content)["Gadget"] = new JsonObject { ["Images"] = new JsonObject { ["Paths"] = new JsonArray("products/gadget.jpg") } };

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(GetProductTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget" }));

        // Assert
        Assert.Equal("Gadget", json.GetProperty("title").GetString());
        Assert.Equal("GAD-1", json.GetProperty("sku").GetString());
        Assert.Equal(12m, json.GetProperty("compareAtPrice").GetDecimal());
        Assert.Equal(2, json.GetProperty("minQuantity").GetInt32());
        Assert.Equal("<p>A gadget.</p>", json.GetProperty("description").GetString());
        Assert.Equal("products/gadget.jpg", json.GetProperty("images")[0].GetString());
        Assert.Equal(10, json.GetProperty("priceTiers")[0].GetProperty("minQuantity").GetInt32());
        Assert.Equal("Wholesale", json.GetProperty("roleDiscounts")[0].GetProperty("role").GetString());
        Assert.Equal("checkbox", json.GetProperty("addOns")[0].GetProperty("kind").GetString());
        Assert.Equal("month", json.GetProperty("plans")[0].GetProperty("interval").GetString());
        Assert.Equal("2026-12-01T09:30:00+00:00", json.GetProperty("plans")[0].GetProperty("effectiveFrom").GetString());
        Assert.Equal("Mug", json.GetProperty("upsells")[0].GetProperty("title").GetString());
        Assert.False(json.GetProperty("published").GetBoolean());
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task GetProduct_RefusesAnItemThatIsNotAProduct()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Add("about", "Article", "About us");

        // Act
        var result = await InvokeAsync(GetProductTool.TheName, harness.Build(), new() { ["contentItemId"] = "about" });

        // Assert
        Assert.StartsWith("Nothing was done: no product has the content item id 'about'", result);
    }

    [Fact]
    public async Task SaveProduct_PublishesTheNewProductByDefault()
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SaveProductTool.TheName, harness.Build(), new()
        {
            ["contentType"] = "Gadget",
            ["title"] = "Desk Lamp",
            ["sku"] = "LAMP-1",
            ["price"] = 49.5m,
        }));

        // Assert
        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.True(json.GetProperty("published").GetBoolean());
    }

    [Fact]
    public async Task SaveProduct_WithPublishFalse_CreatesADraftProductOwnedByTheCaller()
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SaveProductTool.TheName, harness.Build(), new()
        {
            ["contentType"] = "Gadget",
            ["title"] = "Desk Lamp",
            ["description"] = "<p>Bright.</p><script>alert(1)</script>",
            ["images"] = new[] { "products/gadget.jpg" },
            ["sku"] = "LAMP-1",
            ["price"] = 49.5m,
            ["featured"] = true,
            ["publish"] = false,
        }));

        // Assert
        var created = harness.Items[json.GetProperty("contentItemId").GetString()];
        var part = created.GetOrCreate<ProductPart>();
        var content = (JsonObject)created.Content;

        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.False(json.GetProperty("published").GetBoolean());
        Assert.Equal(["create"], harness.Actions);
        Assert.Equal(AgentToolTestContext.UserId, created.Owner);
        Assert.Equal("Desk Lamp", created.DisplayText);
        Assert.Equal("Desk Lamp", content["TitlePart"]?["Title"]?.GetValue<string>());
        Assert.Equal("<p>Bright.</p>", content["HtmlBodyPart"]?["Html"]?.GetValue<string>());
        Assert.Equal("products/gadget.jpg", content["Gadget"]?["Images"]?["Paths"]?[0]?.GetValue<string>());
        Assert.Equal(49.5m, part.Price);
        Assert.Equal("LAMP-1", part.Sku);
        Assert.True(part.Featured);
    }

    [Fact]
    public async Task SaveProduct_RefusesANewProductWithoutATitleOrOfATypeThatIsNotAProduct()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        var services = harness.Build();

        // Act
        var noTitle = await InvokeAsync(SaveProductTool.TheName, services, new() { ["contentType"] = "Gadget", ["price"] = 5m });
        var notAProduct = await InvokeAsync(SaveProductTool.TheName, services, new() { ["contentType"] = "Article", ["title"] = "News" });

        // Assert
        Assert.Equal("Nothing was created: give the product's title.", noTitle);
        Assert.Contains("Gadget, Plain", notAProduct);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SaveProduct_RefusesAPriceAtOrBelowTheStoredSalePrice()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Product.Alter<ProductPart>(part => part.SalePrice = 8m);

        // Act
        var result = await InvokeAsync(SaveProductTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["price"] = 7m });

        // Assert
        Assert.StartsWith("Nothing was changed: The sale price has to be lower than the price", result);
        Assert.Equal(10m, harness.Product.GetOrCreate<ProductPart>().Price);
        Assert.Empty(harness.Actions);
    }

    [Theory]
    [InlineData("currency", "GBP", "'GBP' is not one of the store's currencies")]
    [InlineData("images", "missing.jpg", "the media library has no file 'missing.jpg'")]
    [InlineData("externalUrl", "ftp://example.com", "full web address")]
    [InlineData("purchasable", "false", "decides for all its products")]
    [InlineData("price", "10.001", "has 2 decimal places")]
    public async Task SaveProduct_RefusesAValueTheEditorRefuses(string field, string value, string expected)
    {
        // Arrange
        var harness = new CatalogToolHarness();
        object argument = field switch
        {
            "images" => new[] { value },
            "purchasable" => bool.Parse(value),
            "price" => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            _ => value,
        };

        // Act
        var result = await InvokeAsync(SaveProductTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", [field] = argument });

        // Assert
        Assert.Contains(expected, result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SaveProduct_SetsPurchasableOnATypeThatSellsPerItem_AndPublishes()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Add("car", "Plain", "Car", new ProductPart { Price = 9000m, Currency = "EUR" }, published: true);

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SaveProductTool.TheName, harness.Build(), new() { ["contentItemId"] = "car", ["purchasable"] = false, ["publish"] = true }));

        // Assert
        Assert.False(harness.Items["car"].GetOrCreate<ProductPart>().IsPurchasable);
        Assert.True(json.GetProperty("published").GetBoolean());
        Assert.Equal(["update", "publish"], harness.Actions);
    }

    [Fact]
    public async Task SaveProduct_RefusesToCreateAPublishedProductWithoutPublishContent()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        var services = harness.Build(authorize: (permission, _) => permission.Name != CommonPermissions.PublishContent.Name);

        // Act
        var result = await InvokeAsync(SaveProductTool.TheName, services, new() { ["contentType"] = "Gadget", ["title"] = "Lamp", ["price"] = 5m, ["publish"] = true });

        // Assert
        Assert.StartsWith("Nothing was created: publishing the product needs the permission to publish it.", result);
        Assert.Empty(harness.Actions);
    }

    [Theory]
    [InlineData("publish", "publish", true)]
    [InlineData("unpublish", "unpublish", false)]
    public async Task SetProductStatus_PublishesOrUnpublishes(string status, string action, bool publishedBefore)
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Product.Published = !publishedBefore;

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SetProductStatusTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["status"] = status }));

        // Assert
        Assert.Equal([action], harness.Actions);
        Assert.Equal(publishedBefore, harness.Product.Published);
        Assert.Equal(status + "ed", json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task SetProductStatus_DeletesOnlyWithDeleteContent()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        var refused = await InvokeAsync(SetProductStatusTool.TheName, harness.Build(authorize: (permission, _) => permission.Name != CommonPermissions.DeleteContent.Name), new() { ["contentItemId"] = "gadget", ["status"] = "delete" });

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SetProductStatusTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["status"] = "delete" }));

        // Assert
        Assert.StartsWith("Nothing was deleted", refused);
        Assert.Equal(["remove"], harness.Actions);
        Assert.False(harness.Items.ContainsKey("gadget"));
        Assert.Equal("deleted", json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task SaveProductPlans_KeepsKnownPriceIds_AndTakesTheDatesInTheStoreTimeZone()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Product.Weld(new ProductPricePart { Prices = [new ProductPrice { PriceId = "monthly", Name = "Monthly", Amount = 9m }] });

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SaveProductPlansTool.TheName, harness.Build(), new()
        {
            ["contentItemId"] = "gadget",
            ["plans"] = JsonSerializer.SerializeToElement(new object[]
            {
                new { priceId = "monthly", name = "Monthly", amount = 10m, kind = "recurring", billingDuration = 1, interval = "month", trialDays = 7, minimumAmount = 3m },
                new { name = "Lifetime", amount = 99m, isDefault = true, effectiveTo = "2027-01-01T00:00", billingDuration = 4 },
            }),
        }));

        // Assert
        var prices = harness.Product.GetOrCreate<ProductPricePart>().Prices;

        Assert.Equal(2, prices.Count);
        Assert.Equal("monthly", prices[0].PriceId);
        Assert.Equal(BillingInterval.Month, prices[0].Interval);
        Assert.Null(prices[0].MinimumAmount);
        Assert.NotEqual("monthly", prices[1].PriceId);
        Assert.False(string.IsNullOrEmpty(prices[1].PriceId));
        Assert.Null(prices[1].BillingDuration);
        Assert.True(prices[1].IsDefault);
        Assert.Equal(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), prices[1].EffectiveToUtc);
        Assert.Equal(["update", "saveDraft"], harness.Actions);
        Assert.False(json.GetProperty("published").GetBoolean());
    }

    [Theory]
    [InlineData("{\"name\":\"Monthly\",\"amount\":9,\"kind\":\"recurring\"}", "A recurring price needs a billingDuration")]
    [InlineData("{\"priceId\":\"nope\",\"name\":\"Monthly\",\"amount\":9}", "no price with the id 'nope'")]
    [InlineData("{\"name\":\"Gift\",\"amount\":9,\"currency\":\"GBP\"}", "'GBP' is not one of the store's currencies")]
    [InlineData("{\"name\":\"Gift\",\"amount\":9,\"allowCustomAmount\":true,\"minimumAmount\":20,\"maximumAmount\":10}", "minimumAmount cannot be more than the maximumAmount")]
    public async Task SaveProductPlans_RefusesAPriceThePriceEditorRefuses(string plan, string expected)
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var result = await InvokeAsync(SaveProductPlansTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["plans"] = JsonElement.Parse($"[{plan}]") });

        // Assert
        Assert.Contains(expected, result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SaveProductPlans_RefusesTwoDefaults_AndATypeWithoutThePricePart()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Add("mug", "Plain", "Mug", new ProductPart { Price = 5m });
        var services = harness.Build();
        var plans = JsonElement.Parse("[{\"name\":\"A\",\"amount\":1,\"isDefault\":true},{\"name\":\"B\",\"amount\":2,\"isDefault\":true}]");

        // Act
        var twoDefaults = await InvokeAsync(SaveProductPlansTool.TheName, services, new() { ["contentItemId"] = "gadget", ["plans"] = plans });
        var noPart = await InvokeAsync(SaveProductPlansTool.TheName, services, new() { ["contentItemId"] = "mug", ["plans"] = plans });

        // Assert
        Assert.Equal("Nothing was changed: only one price can be the default.", twoDefaults);
        Assert.Contains("has no Product Price part", noPart);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductPriceTiers_StoresTheDiscountsAndLimitsAsTheEditorDoes()
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SetProductPriceTiersTool.TheName, harness.Build(), new()
        {
            ["contentItemId"] = "gadget",
            ["priceTiers"] = JsonElement.Parse("[{\"minQuantity\":20,\"percentOff\":10},{\"minQuantity\":5,\"percentOff\":5},{\"minQuantity\":5,\"percentOff\":7}]"),
            ["roleDiscounts"] = JsonElement.Parse("[{\"role\":\"wholesale\",\"percentOff\":15}]"),
            ["minQuantity"] = 1,
            ["maxQuantity"] = 50,
            ["quantityStep"] = 5,
        }));

        // Assert
        var part = harness.Product.GetOrCreate<ProductPart>();

        Assert.Equal([5, 20], part.PriceTiers.Select(tier => tier.MinQuantity));
        Assert.Equal(7m, part.PriceTiers[0].PercentOff);
        Assert.Equal("wholesale", Assert.Single(part.RoleDiscounts).Role);
        Assert.Null(part.MinQuantity);
        Assert.Equal(50, part.MaxQuantity);
        Assert.Equal(5, part.QuantityStep);
        Assert.Equal(["update", "saveDraft"], harness.Actions);
        Assert.Equal(2, json.GetProperty("priceTiers").GetArrayLength());
    }

    [Theory]
    [InlineData("priceTiers", "[{\"minQuantity\":1,\"percentOff\":5}]", "minQuantity of 2 or more")]
    [InlineData("priceTiers", "[{\"minQuantity\":3,\"percentOff\":120}]", "percentOff above 0 and up to 100")]
    [InlineData("roleDiscounts", "[{\"role\":\"Anonymous\",\"percentOff\":5}]", "can't be for the Anonymous role")]
    [InlineData("roleDiscounts", "[{\"role\":\"Partners\",\"percentOff\":5}]", "the site has no role 'Partners'")]
    public async Task SetProductPriceTiers_RefusesARowTheEditorWouldDrop(string field, string rows, string expected)
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var result = await InvokeAsync(SetProductPriceTiersTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", [field] = JsonElement.Parse(rows) });

        // Assert
        Assert.Contains(expected, result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductPriceTiers_RefusesAMostBelowTheLeast()
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var result = await InvokeAsync(SetProductPriceTiersTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["minQuantity"] = 10, ["maxQuantity"] = 4 });

        // Assert
        Assert.Contains("can't be less than the least", result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductAddOns_KeepsAnAddOnsId_AndGivesANewOneItsOwn()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        harness.Product.Alter<ProductPart>(part => part.AddOns = [new ProductAddOn { AddOnId = "wrap", Label = "Wrap", Price = 2m }]);

        // Act
        var json = CatalogToolHarness.Read(await InvokeAsync(SetProductAddOnsTool.TheName, harness.Build(), new()
        {
            ["contentItemId"] = "gadget",
            ["addOns"] = JsonElement.Parse("[{\"addOnId\":\"wrap\",\"label\":\"Gift wrap\",\"kind\":\"checkbox\",\"price\":3},{\"label\":\"Engraving\",\"price\":10,\"priceBasis\":\"percentOfPrice\",\"required\":true}]"),
        }));

        // Assert
        var addOns = harness.Product.GetOrCreate<ProductPart>().AddOns;

        Assert.Equal("wrap", addOns[0].AddOnId);
        Assert.Equal("Gift wrap", addOns[0].Label);
        Assert.Equal(ProductAddOnKind.Checkbox, addOns[0].Kind);
        Assert.False(string.IsNullOrEmpty(addOns[1].AddOnId));
        Assert.NotEqual("wrap", addOns[1].AddOnId);
        Assert.Equal(ProductAddOnPriceBasis.PercentOfPrice, addOns[1].PriceBasis);
        Assert.True(addOns[1].Required);
        Assert.Equal(2, json.GetProperty("addOns").GetArrayLength());
    }

    [Theory]
    [InlineData("[{\"addOnId\":\"nope\",\"label\":\"Wrap\"}]", "no add-on with the id 'nope'")]
    [InlineData("[{\"label\":\"Wrap\",\"price\":-1}]", "cannot be below zero")]
    [InlineData("[{\"label\":\"Wrap\",\"price\":150,\"priceBasis\":\"percentOfPrice\"}]", "can't be above 100")]
    [InlineData("[{\"label\":\"Wrap\",\"price\":1.234}]", "has 2 decimal places")]
    public async Task SetProductAddOns_RefusesAnAddOnTheEditorRefusesOrWouldChange(string addOns, string expected)
    {
        // Arrange
        var harness = new CatalogToolHarness();

        // Act
        var result = await InvokeAsync(SetProductAddOnsTool.TheName, harness.Build(), new() { ["contentItemId"] = "gadget", ["addOns"] = JsonElement.Parse(addOns) });

        // Assert
        Assert.Contains(expected, result);
        Assert.Empty(harness.Actions);
    }

    internal static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(Create(toolName), services, arguments);

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            GetProductTool.TheName => new GetProductTool(),
            SaveProductTool.TheName => new SaveProductTool(),
            SetProductStatusTool.TheName => new SetProductStatusTool(),
            SaveProductPlansTool.TheName => new SaveProductPlansTool(),
            SetProductPriceTiersTool.TheName => new SetProductPriceTiersTool(),
            SetProductAddOnsTool.TheName => new SetProductAddOnsTool(),
            SetProductBundleItemsTool.TheName => new SetProductBundleItemsTool(),
            SetGroupedProductsTool.TheName => new SetGroupedProductsTool(),
            _ => new SetProductRecommendationsTool(),
        };

    private static Dictionary<string, object> ArgumentsFor(string toolName)
        => toolName switch
        {
            SaveProductTool.TheName => new() { ["contentItemId"] = "gadget", ["sku"] = "NEW" },
            SetProductStatusTool.TheName => new() { ["contentItemId"] = "gadget", ["status"] = "delete" },
            SaveProductPlansTool.TheName => new() { ["contentItemId"] = "gadget", ["plans"] = JsonElement.Parse("[]") },
            SetProductPriceTiersTool.TheName => new() { ["contentItemId"] = "gadget", ["minQuantity"] = 2 },
            SetProductAddOnsTool.TheName => new() { ["contentItemId"] = "gadget", ["addOns"] = JsonElement.Parse("[]") },
            _ => new() { ["contentItemId"] = "gadget" },
        };
}
