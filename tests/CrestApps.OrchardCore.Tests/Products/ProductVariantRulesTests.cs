using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Services;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Tests.Products;

/// <summary>
/// The product editor's variant rules, which moved from <c>ProductVariantsPartDisplayDriver</c> into
/// <see cref="ProductVariantRules"/>. These pin what the editor did before the move: the options are the type's, in its
/// order; the values typed are split on commas, semicolons and new lines without repeats; an option with no value is
/// left out; a combination that stays keeps its variant and what was typed on it; a variant price is none or zero or
/// more; and a SKU used by two variants is found, ignoring case.
/// </summary>
public sealed class ProductVariantRulesTests
{
    /// <summary>
    /// The options are the type's, trimmed, without blanks or repeats, in the type's order.
    /// </summary>
    [Fact]
    public void GetOptionNames_ReturnsTheTypesOptionsInOrder()
    {
        // Arrange
        var definition = VariantsPart(" Size ", "Color", "", "size", null, "Material");

        // Act
        var names = ProductVariantRules.GetOptionNames(definition);

        // Assert
        Assert.Equal(["Size", "Color", "Material"], names);
    }

    /// <summary>
    /// A type without variant options, or without the part's settings, has no options.
    /// </summary>
    [Fact]
    public void GetOptionNames_WhenTheTypeHasNoOptions_ReturnsNone()
    {
        // Act
        var none = ProductVariantRules.GetOptionNames(null);

        // Assert
        Assert.Empty(none);
    }

    /// <summary>
    /// Values are split on commas, semicolons and new lines, trimmed, without blanks or repeats in any case.
    /// </summary>
    [Fact]
    public void SplitValues_SplitsOnCommasSemicolonsAndNewLines()
    {
        // Act
        var values = ProductVariantRules.SplitValues(" Small, Medium;large\nSMALL,, \n Large ");

        // Assert
        Assert.Equal(["Small", "Medium", "large"], values);
        Assert.Empty(ProductVariantRules.SplitValues(null));
    }

    /// <summary>
    /// An option with no value is left out, and the others keep the type's order.
    /// </summary>
    [Fact]
    public void BuildOptions_LeavesOutAnOptionWithNoValue()
    {
        // Arrange
        var typed = new Dictionary<string, string>
        {
            ["Size"] = "S, M",
            ["Color"] = "  ",
            ["Material"] = "Wool",
        };

        // Act
        var options = ProductVariantRules.BuildOptions(["Size", "Color", "Material"], name => ProductVariantRules.SplitValues(typed[name]));

        // Assert
        Assert.Equal(["Size", "Material"], options.Select(option => option.Name));
        Assert.Equal(["S", "M"], options[0].Values);
        Assert.Equal(["Wool"], options[1].Values);
    }

    /// <summary>
    /// A combination that stays keeps its variant, with its id, SKU and price; a new one gets a new variant; one gone
    /// is dropped.
    /// </summary>
    [Fact]
    public void Apply_KeepsTheVariantsOfTheCombinationsThatStay()
    {
        // Arrange
        var small = new ProductVariant { VariantId = "v-small", Sku = "TEE-S", Price = 10m, Options = new(StringComparer.OrdinalIgnoreCase) { ["Size"] = "S" } };
        var large = new ProductVariant { VariantId = "v-large", Sku = "TEE-L", Options = new(StringComparer.OrdinalIgnoreCase) { ["Size"] = "L" } };
        var part = new ProductVariantsPart { Variants = [small, large] };
        var options = ProductVariantRules.BuildOptions(["Size"], _ => ["s", "M"]);

        // Act
        ProductVariantRules.Apply(part, options);

        // Assert
        Assert.Same(options, part.Options);
        Assert.Equal(2, part.Variants.Count);
        Assert.Same(small, part.Variants[0]);
        Assert.Equal("TEE-S", part.Variants[0].Sku);
        Assert.Equal(10m, part.Variants[0].Price);
        Assert.Equal("s", part.Variants[0].Options["Size"]);
        Assert.False(string.IsNullOrEmpty(part.Variants[1].VariantId));
        Assert.NotEqual("v-large", part.Variants[1].VariantId);
        Assert.Equal("M", part.Variants[1].Options["Size"]);
    }

    /// <summary>
    /// With no options left, the product has no variants.
    /// </summary>
    [Fact]
    public void Apply_WhenNoOptionIsLeft_DropsEveryVariant()
    {
        // Arrange
        var part = new ProductVariantsPart { Variants = [new ProductVariant { VariantId = "v-1", Options = new() { ["Size"] = "S" } }] };

        // Act
        ProductVariantRules.Apply(part, null);

        // Assert
        Assert.Empty(part.Options);
        Assert.Empty(part.Variants);
    }

    /// <summary>
    /// A variant price is none, or zero or more.
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(0.0, true)]
    [InlineData(9.99, true)]
    [InlineData(-0.01, false)]
    public void IsValidPrice_AcceptsNoneOrZeroOrMore(double? price, bool expected)
    {
        // Act
        var valid = ProductVariantRules.IsValidPrice((decimal?)price);

        // Assert
        Assert.Equal(expected, valid);
    }

    /// <summary>
    /// A SKU two variants use is found once, whatever its case; blank SKUs are not.
    /// </summary>
    [Fact]
    public void FindDuplicateSkus_FindsTheSkusUsedTwice()
    {
        // Arrange
        ProductVariant[] variants =
        [
            new() { Sku = "TEE-S" },
            new() { Sku = "tee-s" },
            new() { Sku = "TEE-M" },
            new() { Sku = "" },
            new() { Sku = "" },
            new() { Sku = null },
        ];

        // Act
        var duplicates = ProductVariantRules.FindDuplicateSkus(variants);

        // Assert
        Assert.Equal(["TEE-S"], duplicates);
    }

    private static ContentTypePartDefinition VariantsPart(params string[] optionNames)
        => new(nameof(ProductVariantsPart), new ContentPartDefinition(nameof(ProductVariantsPart), [], []), new JsonObject
        {
            [nameof(ProductVariantsPartSettings)] = JsonSerializer.SerializeToNode(new ProductVariantsPartSettings
            {
                Options = [.. optionNames.Select(name => new ProductVariantOptionSettings { Name = name })],
            }),
        });
}
