using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Shipping.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Shipping.Recipes;

/// <summary>
/// Describes <see cref="ShippingPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ShippingPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ShippingPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "How much a product weighs, how big it is, and the shipping class it is in. A variant can weigh more or less, and be bigger or smaller, than its product.",
            (nameof(ShippingPart.Weight), DecimalNumber("The weight of one unit in the store's weight unit, or null when it isn't known (it then counts as nothing).", optional: true)),
            (nameof(ShippingPart.ShippingClass), Text("The product's shipping class, such as Bulky, or null for none.")),
            (nameof(ShippingPart.VariantWeights), MapOf(RecipeStepSchemaBuilders.Number(), "The weight of variants that differ from the product's, by variant id.")),
            (nameof(ShippingPart.Length), DecimalNumber("The length of one unit, packed, in centimeters for a store weighing in kilograms and inches otherwise, or null when it isn't known.", optional: true)),
            (nameof(ShippingPart.Width), DecimalNumber("The width of one unit, packed, in the same unit as Length, or null.", optional: true)),
            (nameof(ShippingPart.Height), DecimalNumber("The height of one unit, packed, in the same unit as Length, or null.", optional: true)),
            (nameof(ShippingPart.VariantDimensions), MapOf(Record(
                "The size of one unit, packed: its length, width and height, in centimeters for a store weighing in kilograms and inches otherwise.",
                (nameof(ShippingDimensions.Length), DecimalNumber("The length.")),
                (nameof(ShippingDimensions.Width), DecimalNumber("The width.")),
                (nameof(ShippingDimensions.Height), DecimalNumber("The height."))), "The size of variants that differ from the product's, by variant id.")));
}
