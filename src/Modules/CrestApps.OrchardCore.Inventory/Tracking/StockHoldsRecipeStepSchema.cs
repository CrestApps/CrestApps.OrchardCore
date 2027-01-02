using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The schema of the <c>StockHolds</c> recipe step.
/// </summary>
internal sealed class StockHoldsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => InventoryConstants.StockHoldsRecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                ("Holds", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("Demand", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(3).Description("The demand the units are held for, as Kind:Id, such as PurchaseRequisition:…")),
                            ("StockItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The stock item.")),
                            ("LocationId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The location; the default location when empty.")),
                            ("Quantity", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("How many units the demand holds.")))
                        .Required("Demand", "StockItemId", "Quantity")
                        .AdditionalProperties(false))
                    .Description("The units to hold for each demand.")),
            ],
            ["Holds"]);
}
