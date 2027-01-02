using System.Text.Json.Nodes;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>
/// The entry names of the RMM recipe steps.
/// </summary>
internal static class RmmRecipeEntries
{
    public const string Connections = "Connections";

    public const string Mappings = "Mappings";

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

    public static JsonSchemaBuilder Boolean(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description(description);
}
