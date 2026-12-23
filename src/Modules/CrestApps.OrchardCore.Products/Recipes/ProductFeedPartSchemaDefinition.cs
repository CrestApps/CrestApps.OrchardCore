using CrestApps.OrchardCore.Products.Feeds;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Products.Recipes;

/// <summary>
/// Describes <see cref="ProductFeedPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ProductFeedPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProductFeedPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "What a product says to feeds that the product itself doesn't: its brand and identifiers, its condition, its Google category, or that it stays out of them.",
            (nameof(ProductFeedPart.Brand), Text("The product's brand.")),
            (nameof(ProductFeedPart.Gtin), Text("The GTIN (UPC, EAN, ISBN) of the product, or of each variant by its id.")),
            (nameof(ProductFeedPart.VariantGtins), MapOf(RecipeStepSchemaBuilders.String(), "The GTIN of each variant, by variant id.")),
            (nameof(ProductFeedPart.Mpn), Text("The manufacturer's part number.")),
            (nameof(ProductFeedPart.Condition), Text("The product's condition, as the feeds name it.")),
            (nameof(ProductFeedPart.GoogleProductCategory), Text("The product's Google product category, by name or number, such as Apparel & Accessories > Clothing.")),
            (nameof(ProductFeedPart.ExcludeFromFeeds), Flag("Whether the product stays out of the feeds.")),
            (nameof(ProductFeedPart.ShowToAgents), Flag("Whether AI agents may show the product to buyers, or null for the store's default.", optional: true)),
            (nameof(ProductFeedPart.AgentCheckout), Flag("Whether AI agents may check the product out for a buyer, or null for the store's default.", optional: true)));
}
