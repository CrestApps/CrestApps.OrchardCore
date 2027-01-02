using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The schema of the <c>TrackedUnits</c> recipe step.
/// </summary>
internal sealed class TrackedUnitsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => InventoryConstants.TrackedUnitsRecipeStep;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (TrackedUnitsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The unit's id; omit it to create one.")),
                            ("StockItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The stock item.")),
                            ("Kind", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum("Serial", "Lot").Description("A serial number or a lot.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).MaxLength(SerialNumberText.MaxLength).Description("The serial or lot number.")),
                            ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The stock item's title.")),
                            ("Sku", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The stock item's SKU.")),
                            ("LocationId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The stock location.")),
                            ("Quantity", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("Units received: 1 for a serial number.")),
                            ("Issued", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("Units issued.")),
                            ("ExpiresOn", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The last day a lot may be used.")),
                            ("PurchaseOrderId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The purchase order it was received for.")),
                            ("AssetId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The asset it became.")),
                            ("Note", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("A note.")),
                            ("Issues", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("Each issue of the units: IssuedFor (Kind:Id), AccountId, Quantity, Utc, ActorName, Reason.")),
                            ("ReceivedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it was received, in UTC.")))
                        .Required("StockItemId", "Kind", "Number")
                        .AdditionalProperties(true))
                    .Description("The serial numbers and lots to create or update by id.")),
            ],
            [TrackedUnitsRecipeStep.EntriesName]);
}
