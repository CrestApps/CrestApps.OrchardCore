using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.AI.Core.Recipes;

/// <summary>
/// Builds the recipe schemas of the access rules stored on tools configured as data: tool instances
/// (<c>AIToolInstanceAccessMetadata</c>), MCP and A2A connections (<c>McpConnectionAccessMetadata</c>,
/// <c>A2AConnectionAccessMetadata</c>), agent profiles (<c>AIAgentAccessMetadata</c>) and the MCP server's prompts and
/// resources (<c>McpCapabilityAccessMetadata</c>).
/// </summary>
public static class AIToolAccessRecipeSchemas
{
    private static readonly string[] _callers = ["Default", "Anyone", "SignedInUsers", "Permissions"];

    private static readonly string[] _kinds = ["Unspecified", "Read", "Write", "External", "Destructive", "Security"];

    /// <summary>
    /// Builds the schema of who may call a record.
    /// </summary>
    /// <param name="description">What the rule is stored on.</param>
    /// <returns>The schema.</returns>
    public static JsonSchemaBuilder BuildCallerSettingsSchema(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description(description)
            .Properties(CallerProperties())
            .AdditionalProperties(true);

    /// <summary>
    /// Builds the schema of the access rule of a tool instance.
    /// </summary>
    /// <returns>The schema.</returns>
    public static JsonSchemaBuilder BuildToolInstanceAccessSchema()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("Who may call the instance, what it does, whether each call needs an approval, and whether the MCP server and WebMCP may offer it. An instance without it needs its own permission (AccessAITool_{name}) and has its source's minimum kind.")
            .Properties(
            [
                .. CallerProperties(),
                ("Kind", KindSchema("What the instance does. Raised to its source's minimum, never lowered.")),
                ("RequiresApproval", RecipeStepSchemaBuilders.Boolean().Description("Whether a person approves each call, on top of what the kind needs.")),
                ("ExposeToMcp", RecipeStepSchemaBuilders.Boolean().Description("Whether the site's MCP server may offer the instance, when its settings list it too. Default false.")),
                ("ExposeToWebMcp", RecipeStepSchemaBuilders.Boolean().Description("Whether WebMCP may offer the instance, when its settings list it too. Default false.")),
            ])
            .AdditionalProperties(true);

    /// <summary>
    /// Builds the schema of the access rule of a remote connection, or of one of its tools.
    /// </summary>
    /// <param name="description">What the rule is stored on.</param>
    /// <param name="withToolOverrides">Whether the rule holds per-tool overrides (MCP connections).</param>
    /// <returns>The schema.</returns>
    public static JsonSchemaBuilder BuildConnectionAccessSchema(string description, bool withToolOverrides = false)
    {
        (string, JsonSchemaBuilder)[] properties =
        [
            .. CallerProperties(),
            ("Kind", KindSchema("What the remote tools do. Unspecified reads as External.")),
            ("RequiresApproval", RecipeStepSchemaBuilders.Boolean().Description("Whether a person approves each call, on top of what the kind needs.")),
        ];

        if (withToolOverrides)
        {
            properties =
            [
                .. properties,
                ("Tools", new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .AdditionalProperties(BuildConnectionAccessSchema("The rule of one remote tool. Callers Default and Kind Unspecified fall back to the connection's."))
                    .Description("Per-tool overrides, keyed by the remote tool's name.")),
            ];
        }

        return new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description(description)
            .Properties(properties)
            .AdditionalProperties(true);
    }

    private static (string, JsonSchemaBuilder)[] CallerProperties() =>
    [
        ("Callers", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(_callers).Description("Who may call: Default (the record's own permission), Anyone, SignedInUsers, or Permissions (any of the permissions listed).")),
        ("Permissions", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(RecipeStepSchemaBuilders.String()).Description("Names of Orchard Core permissions, any of which lets a caller in, when Callers is Permissions. Unknown names let nobody in.")),
    ];

    private static JsonSchemaBuilder KindSchema(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(_kinds).Description(description);
}
