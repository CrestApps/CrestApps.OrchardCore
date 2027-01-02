using System.Text.Json.Nodes;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>
/// The entry names of the Expenses recipe steps.
/// </summary>
internal static class ExpensesRecipeEntries
{
    public const string Categories = "Categories";

    public const string Policies = "Policies";

    public const string MileageRates = "MileageRates";

    public const string Reports = "Reports";

    public static string Text(JsonObject data, string name)
        => data[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static JsonSchemaBuilder Entries(string description, params (string Name, JsonSchemaBuilder Schema)[] properties)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Array)
            .Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties([("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id; omit it to match by name or create one.")), .. properties])
                .AdditionalProperties(true))
            .Description(description);

    public static JsonSchemaBuilder String(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

    public static JsonSchemaBuilder Number(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Number | SchemaValueType.Null).Description(description);

    public static JsonSchemaBuilder Boolean(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description(description);
}
