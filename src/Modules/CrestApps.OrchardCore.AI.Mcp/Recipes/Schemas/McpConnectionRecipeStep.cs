using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.AI.Mcp.Recipes.Schemas;

/// <summary>
/// Schema for the "McpConnection" recipe step — creates or updates MCP client connections.
/// </summary>
public sealed class McpConnectionRecipeStep : IRecipeStep
{
    private JsonSchema _cached;

    public string Name => "McpConnection";

    /// <summary>
    /// Retrieves the schema async.
    /// </summary>
    public ValueTask<JsonSchema> GetSchemaAsync(CancellationToken cancellationToken = default)
    {
        _cached ??= CreateSchema();

        return ValueTask.FromResult(_cached);
    }

    private static JsonSchema CreateSchema()
    {
        var propertiesSchema = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Transport-specific MCP client metadata grouped by metadata object name. Known built-in metadata objects are SseMcpConnectionMetadata and StdioMcpConnectionMetadata, and extra objects are allowed for future transport extensions.")
            .Properties(
                ("SseMcpConnectionMetadata", AIConnectionMetadataSchemaBuilders.BuildSseMcpConnectionMetadataSchema()),
                ("StdioMcpConnectionMetadata", AIConnectionMetadataSchemaBuilders.BuildStdioMcpConnectionMetadataSchema()),
                ("SecretReferences", AIConnectionMetadataSchemaBuilders.BuildSecretReferencesSchema(AIConnectionMetadataSchemaBuilders.ConnectionCredentials)),
                ("McpConnectionAccessMetadata", AIToolAccessRecipeSchemas.BuildConnectionAccessSchema("Who may call the connection's remote tools, what they do and whether each call needs an approval, with per-tool overrides. A connection without it needs its own permission (AccessMcpConnection_{id}) and is External.", withToolOverrides: true)),
                ("McpConnectionToolPins", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Description("The remote tools an administrator accepted: a hash of each tool's name, description and input schema. A tool that is new or changed is not offered until it is accepted.")
                    .Properties(
                        ("Tools", new JsonSchemaBuilder().Type(SchemaValueType.Object).AdditionalProperties(RecipeStepSchemaBuilders.String()).Description("The accepted hash of each tool, keyed by the tool's name.")),
                        ("AcceptedUtc", RecipeStepSchemaBuilders.String().Description("When tools were last accepted.")))
                    .AdditionalProperties(true)))
            .AdditionalProperties(true);

        var connectionSchema = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("ItemId", RecipeStepSchemaBuilders.String().Description("Optional unique identifier. When supplied and found, the existing MCP connection is updated.")),
                ("DisplayText", RecipeStepSchemaBuilders.String().Description("Human-readable name shown for the MCP connection in the admin UI.")),
                ("Source", RecipeStepSchemaBuilders.String().Description("MCP transport type. Known built-in values are 'sse' for remote HTTP/SSE servers and 'stdio' for local process-based servers.")),
                ("CreatedUtc", RecipeStepSchemaBuilders.String().Description("Optional creation timestamp to preserve during import.")),
                ("ModifiedUtc", RecipeStepSchemaBuilders.String().Description("Optional last-modified timestamp to preserve during import.")),
                ("OwnerId", RecipeStepSchemaBuilders.String().Description("Optional owner user identifier.")),
                ("Author", RecipeStepSchemaBuilders.String().Description("Optional author name recorded with the connection.")),
                ("Properties", propertiesSchema))
            .AdditionalProperties(true);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            "McpConnection",
            [("Connections", RecipeStepSchemaBuilders.Array(connectionSchema, 1).Description("The MCP connections to create or update."))],
            ["Connections"]);
    }
}
