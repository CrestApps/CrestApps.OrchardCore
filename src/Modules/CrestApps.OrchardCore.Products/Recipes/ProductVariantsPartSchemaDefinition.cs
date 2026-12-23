using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Products.Recipes;

/// <summary>
/// Describes <see cref="ProductVariantsPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ProductVariantsPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProductVariantsPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => Record(
            "The settings of the part on a content type.",
            (nameof(ProductVariantsPartSettings), Record(
                "The options of a product type's variants.",
                (nameof(ProductVariantsPartSettings.Options), ListOf(Record(
                    "One option of a product type, such as Size.",
                    (nameof(ProductVariantOptionSettings.Name), Text("The option's name, such as Size.")),
                    (nameof(ProductVariantOptionSettings.Filterable), Flag("Whether listings can offer a filter on the option."))), "The options the variants of the type are made of.")))));

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The versions a product is sold in: its options (Size, Color) and one variant per combination of their values, each with its own SKU, price, compare-at price, image and an on/off switch.",
            (nameof(ProductVariantsPart.Options), ListOf(Record(
                "The values a product offers for one option, such as S, M and L for Size.",
                (nameof(ProductOption.Name), Text("The option's name, such as Size.")),
                (nameof(ProductOption.Values), TextList("The values the product offers for the option, such as Small and Large."))), "The values the product offers for each option.")),
            (nameof(ProductVariantsPart.Variants), ListOf(Record(
                "One version of a product: a value for each option, with what is sold at that combination.",
                (nameof(ProductVariant.VariantId), Text("The variant's id, which stays the same while the variant exists.")),
                (nameof(ProductVariant.Options), MapOf(RecipeStepSchemaBuilders.String(), "The value of each option, by option name.")),
                (nameof(ProductVariant.Sku), Text("The variant's SKU. The product's SKU is used when it is empty.")),
                (nameof(ProductVariant.Price), DecimalNumber("The variant's price. The product's price is used when it is empty.", optional: true)),
                (nameof(ProductVariant.CompareAtPrice), DecimalNumber("The price shown crossed out beside the variant's price, or null.", optional: true)),
                (nameof(ProductVariant.SalePrice), DecimalNumber("The variant's sale price, during the product's sale. A variant without one is on sale at the product's sale price when it sells at the product's price, and not on sale when it has a price of its own.", optional: true)),
                (nameof(ProductVariant.ImagePath), Text("The path of the variant's image in the media library.")),
                (nameof(ProductVariant.Enabled), Flag("Whether buyers can choose the variant."))), "One variant per combination of option values.")));
}
