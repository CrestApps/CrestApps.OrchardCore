using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.PointOfSale.Recipes;

/// <summary>
/// Describes the <c>Registers</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class RegistersRecipeStepSchema : RecordsRecipeStepSchemaBase
{
    public override string Name => PosConstants.Recipes.Registers;

    protected override string EntriesName => RegistersStep.EntriesName;

    protected override string Description => "Creates or updates point-of-sale registers, matched by ItemId, then by name. Import the stock locations and the departments its keys name first.";

    protected override string EntryDescription => "A register: a till at one of the store's locations.";

    protected override IEnumerable<string> RequiredEntryProperties => ["Name", "LocationId", "Address"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetEntryProperties()
        =>
        [
            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The register's name, such as the store and till it's at.")),
            ("LocationId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id of the stock location the register sells from.")),
            ("Address", PostalAddress("The store's address, by which its sales are taxed. AddressLine1, City and Country are needed.")),
            ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The three-letter currency the register sells in, or none for the store's.")),
            ("Roles", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("The roles whose users can sell on the register.")),
            ("IsEnabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the register is in use.")),
            ("Keys", ListOf(
                Record(
                    "A department key.",
                    ("DepartmentId", Text("The department the key rings up.")),
                    ("Label", Text("What the key reads, or null for the department's name.")),
                    ("PresetAmount", DecimalNumber("The amount the key rings up when nothing is keyed in, or null for a key that needs an amount keyed in first.", optional: true))),
                "The department keys on its keypad, in order. None shows a key for every department that's on.")),
        ];
}
