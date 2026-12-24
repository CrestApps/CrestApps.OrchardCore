using CrestApps.OrchardCore.Products.Core.Listing;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Products.Recipes;

/// <summary>
/// Describes <see cref="ProductPageSettings"/> to CrestApps Recipes.
/// </summary>
internal static class ProductPageSettingsSchema
{
    /// <summary>
    /// Builds the schema of the settings.
    /// </summary>
    public static JsonSchemaBuilder Build()
        => Record(
            "Content-type-level settings for how a product's own page shows it.",
            (nameof(ProductPageSettings.ShowDetails), Flag("Whether the product page shows the price, the specification table and the product actions.")),
            (nameof(ProductPageSettings.InquiryLabel), Text("The label of the button shown on a product that cannot be bought online, such as \"Request information\". No button is shown when it is empty.")),
            (nameof(ProductPageSettings.InquiryUrl), Text("Where the inquiry button leads, such as a contact page. {id} and {title} are replaced with the product's identifier and title.")));
}
