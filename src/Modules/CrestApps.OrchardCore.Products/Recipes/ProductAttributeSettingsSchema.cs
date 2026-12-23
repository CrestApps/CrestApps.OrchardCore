using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Products.Recipes;

/// <summary>
/// Describes <see cref="ProductAttributeSettings"/> to CrestApps Recipes.
/// </summary>
internal static class ProductAttributeSettingsSchema
{
    /// <summary>
    /// Builds the schema of the settings.
    /// </summary>
    public static JsonSchemaBuilder Build()
        => Record(
            "Field-level settings that make a content field a product attribute: something visitors can filter or sort by, or see on a product card and in the specification table.",
            (nameof(ProductAttributeSettings.Filterable), Flag("Whether the field can be offered as a filter on a listing page.")),
            (nameof(ProductAttributeSettings.Sortable), Flag("Whether the field can be offered as a sort option. Only numeric and date fields sort.")),
            (nameof(ProductAttributeSettings.Searchable), Flag("Whether the field's text is matched by keyword search.")),
            (nameof(ProductAttributeSettings.ShowOnCard), Flag("Whether the value is shown as a short chip on the product card.")),
            (nameof(ProductAttributeSettings.ShowInSpecifications), Flag("Whether the value is shown in the specification table on list rows and the product page.")),
            (nameof(ProductAttributeSettings.Label), Text("The label shown to visitors. The field's display name is used when it is empty.")),
            (nameof(ProductAttributeSettings.NumberFormat), Text("The .NET format string for numbers, such as 0 for a year or #,0 for a mileage. Numbers are shown with thousands separators when it is empty.")),
            (nameof(ProductAttributeSettings.Suffix), Text("Text shown after a number, such as mi or sq ft.")),
            (nameof(ProductAttributeSettings.SwatchColors), MapOf(RecipeStepSchemaBuilders.String(), "The colors of the field's values when a filter draws them as swatches, keyed by value name, such as Midnight to #191970. A value with no color here uses its own name when that is a CSS color.")),
            (nameof(ProductAttributeSettings.TermColorField), Text("For a taxonomy field, the name of a text field on the terms that holds each term's swatch color, so a color is set once on its term.")));
}
